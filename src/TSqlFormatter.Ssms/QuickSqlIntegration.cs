using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.OLE.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Operations;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.IdeShared;
using Task = System.Threading.Tasks.Task;
using IConnectionPoint = System.Runtime.InteropServices.ComTypes.IConnectionPoint;
using IConnectionPointContainer = System.Runtime.InteropServices.ComTypes.IConnectionPointContainer;

namespace TSqlFormatter.Ssms;

/// <summary>One command filter per text view. Only plain Tab in the active SQL document
/// is eligible. All other commands stay in the normal SSMS command chain.</summary>
internal sealed class QuickSqlIntegration : IVsTextManagerEvents, IDisposable
{
    private readonly IVsTextManager manager;
    private readonly IVsMonitorSelection selection;
    private readonly IVsEditorAdaptersFactoryService adapters;
    private readonly ITextUndoHistoryRegistry undo;
    private readonly JoinableTaskFactory tasks;
    private readonly SsmsOptionsPage options;
    private readonly EnvDTE.DTE? dte;
    private readonly CancellationToken shutdown;
    private readonly Dictionary<IVsTextView, Filter> filters = new();
    private readonly IConnectionPoint? events;
    private readonly int cookie;
    private readonly EnvDTE.WindowEvents? windows;
    private static readonly bool trace = Environment.GetEnvironmentVariable("TSQLFORMATTER_QUICKSQL_TRACE") == "1";

    internal static void Trace(string message)
    {
        if (trace) ActivityLog.LogInformation("T-SQL Formatter SSMS", "Quick SQL: " + message);
    }

    internal QuickSqlIntegration(IVsTextManager manager, IVsMonitorSelection selection,
        IVsEditorAdaptersFactoryService adapters, ITextUndoHistoryRegistry undo, JoinableTaskFactory tasks,
        SsmsOptionsPage options, EnvDTE.DTE? dte, CancellationToken shutdown)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.manager = manager;
        this.selection = selection;
        this.adapters = adapters;
        this.undo = undo;
        this.tasks = tasks;
        this.options = options;
        this.dte = dte;
        this.shutdown = shutdown;
        Guid id = typeof(IVsTextManagerEvents).GUID;
        ((IConnectionPointContainer)manager).FindConnectionPoint(ref id, out events);
        events?.Advise(this, out cookie);
        windows = dte?.Events.WindowEvents;
        if (windows != null) windows.WindowActivated += WindowActivated;
        AttachActiveView();
        Trace("initialized");
    }

    private void WindowActivated(EnvDTE.Window active, EnvDTE.Window previous)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        AttachActiveView();
    }

    private void AttachActiveView()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            if (ActiveQueryEditor.TryRead(manager, out var editor, selection)) OnRegisterView(editor.View);
        }
        catch (Exception ex) { LogFailure(ex); }
    }

    public void OnRegisterView(IVsTextView view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (filters.ContainsKey(view)) return;
        var filter = new Filter(this, view);
        if (ErrorHandler.Succeeded(view.AddCommandFilter(filter, out filter.Next)))
        {
            filters.Add(view, filter);
            Trace("attached");
        }
    }

    public void OnUnregisterView(IVsTextView view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!filters.TryGetValue(view, out var filter)) return;
        filters.Remove(view);
        view.RemoveCommandFilter(filter);
    }

    public void OnRegisterMarkerType(int type) { }
    public void OnUserPreferencesChanged(VIEWPREFERENCES[] views, FRAMEPREFERENCES[] frames,
        LANGPREFERENCES[] languages, FONTCOLORPREFERENCES[] colors) { }

    public void Dispose()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (windows != null) windows.WindowActivated -= WindowActivated;
        events?.Unadvise(cookie);
        foreach (var view in filters.Keys.ToArray()) OnUnregisterView(view);
    }

    private sealed class Filter : IOleCommandTarget
    {
        private readonly QuickSqlIntegration owner;
        private readonly IVsTextView view;
        internal IOleCommandTarget Next = null!;

        internal Filter(QuickSqlIntegration owner, IVsTextView view)
        {
            this.owner = owner;
            this.view = view;
        }

        public int QueryStatus(ref Guid group, uint count, OLECMD[] commands, IntPtr text)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Next.QueryStatus(ref group, count, commands, text);
        }

        public int Exec(ref Guid group, uint id, uint options, IntPtr input, IntPtr output)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (group == VSConstants.VSStd2K && id == (uint)VSConstants.VSStd2KCmdID.TAB)
            {
                try { if (owner.TryExpand(view)) return VSConstants.S_OK; }
                catch (Exception ex) { LogFailure(ex); }
            }
            return Next.Exec(ref group, id, options, input, output);
        }
    }

    private bool TryExpand(IVsTextView view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Trace("Tab");
        if (shutdown.IsCancellationRequested || !options.QuickSql ||
            !ActiveQueryEditor.TryRead(manager, out var editor, selection))
            return false;
        var textView = adapters.GetWpfTextView(view);
        if (textView == null || !ReferenceEquals(textView, adapters.GetWpfTextView(editor.View)) ||
            !textView.HasAggregateFocus || !textView.Selection.IsEmpty ||
            textView.Caret.InVirtualSpace || !editor.TryCaptureCaret(adapters, out var snapshot, out int caret) ||
            snapshot.Length > 256 * 1024) return false;

        int start = Math.Max(0, caret - 1024);
        if (!QuickSql.IsCandidate(snapshot.GetText(start, Math.Min(snapshot.Length, caret + 1) - start), caret - start))
            return false;
        var plan = QuickSql.Plan(snapshot.GetText(), caret, shutdown);
        Trace(plan?.Action.ToString() ?? "no expansion");
        if (plan == null) return false;
        if (plan.Action == QuickSqlAction.SelectFrom)
        {
            var snippet = new SnippetStore().Load().First(s => s.Key.Equals("ssf", StringComparison.OrdinalIgnoreCase));
            string body = SnippetExpander.Expand(snippet.Body).Text;
            return editor.TryApplyEdit(snapshot, plan.Span.StartOffset, plan.Span.Length, body, "Expand SSF", adapters, undo);
        }

        if (!options.QuickSqlCatalog) return false;
        var active = QuickSqlCatalog.Active(selection);
        Trace(active?.GetType().Name ?? "no connection");
        if (active == null)
        {
            Status(SettingsAppearance.Text("Нет подключения текущей вкладки.", "No active query connection."));
            return true;
        }

        var database = active.Database;
        var clone = (DbConnection)((ICloneable)active).Clone();
        tasks.RunAsync(() => ApplyAsync(editor, snapshot, caret, plan, active, clone, database))
            .FileAndForget("TSqlFormatter.Ssms/QuickSql");
        return true;
    }

    private async Task ApplyAsync(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret, QuickSql plan,
        DbConnection active, DbConnection clone, string database)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            string? replacement;
            using (clone)
                replacement = await Task.Run(() => QuickSqlCatalog.ExpandAsync(clone, database, plan, timeout.Token), timeout.Token);
            await tasks.SwitchToMainThreadAsync(shutdown);
            Trace(replacement == null ? "no match" : "resolved");
            if (!options.QuickSql || !options.QuickSqlCatalog ||
                !ActiveQueryEditor.TryRead(manager, out var current, selection) ||
                !ReferenceEquals(current.View, editor.View) || !ReferenceEquals(active, QuickSqlCatalog.Active(selection)) ||
                !string.Equals(database, active.Database, StringComparison.Ordinal) ||
                !current.TryCaptureCaret(adapters, out var latest, out var position) ||
                !ReferenceEquals(snapshot, latest) || position != caret ||
                adapters.GetWpfTextView(current.View) is not { HasAggregateFocus: true, Selection.IsEmpty: true } view) return;
            if (replacement == null)
            {
                Status(plan.Action == QuickSqlAction.JoinCondition
                    ? SettingsAppearance.Text("Нет однозначной связи по внешнему ключу.", "No unique foreign key relationship.")
                    : SettingsAppearance.Text("Не удалось определить все столбцы.", "Could not resolve every column."));
                return;
            }

            var span = plan.Span;
            if (current.TryApplyEdit(snapshot, span.StartOffset, span.Length, replacement, "Expand SQL", adapters, undo))
            {
                view.Caret.MoveTo(new SnapshotPoint(view.TextBuffer.CurrentSnapshot, span.StartOffset + replacement.Length));
                Trace("applied");
            }
        }
        catch (Exception ex) when (!shutdown.IsCancellationRequested)
        {
            await tasks.SwitchToMainThreadAsync(shutdown);
            LogFailure(ex);
            Status(SettingsAppearance.Text("Не удалось получить метаданные.", "Unable to read database metadata."));
        }
        catch (OperationCanceledException) { }
    }

    private static void LogFailure(Exception ex) =>
        ActivityLog.LogWarning("T-SQL Formatter SSMS", "Quick SQL: " + ex.GetType().Name);

    private void Status(string text)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (dte != null) dte.StatusBar.Text = "Quick SQL: " + text;
    }
}
