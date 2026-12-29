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
using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.IdeShared;
using Task = System.Threading.Tasks.Task;
using IConnectionPoint = System.Runtime.InteropServices.ComTypes.IConnectionPoint;
using IConnectionPointContainer = System.Runtime.InteropServices.ComTypes.IConnectionPointContainer;

namespace TSqlFormatter.Ssms;

/// <summary>One command filter per view. Snippet navigation takes precedence over query expansion.</summary>
internal sealed partial class QuickSqlIntegration : IVsTextManagerEvents, IDisposable
{
    private readonly IVsTextManager manager;
    private readonly IVsMonitorSelection selection;
    private readonly IVsEditorAdaptersFactoryService adapters;
    private readonly ITextUndoHistoryRegistry undo;
    private readonly JoinableTaskFactory tasks;
    private readonly SsmsOptionsPage options;
    private readonly Func<System.Windows.Forms.Form, System.Windows.Forms.DialogResult> showDialog;
    private readonly Func<TSqlFormatter.Core.Formatting.FormattingOptions> profile;
    private readonly EnvDTE.DTE? dte;
    private readonly CancellationToken shutdown;
    private readonly Dictionary<IVsTextView, Filter> filters = new();
    private readonly QuickSqlShortcuts shortcuts = new();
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
        SsmsOptionsPage options, EnvDTE.DTE? dte, CancellationToken shutdown,
        Func<TSqlFormatter.Core.Formatting.FormattingOptions> profile, Func<System.Windows.Forms.Form, System.Windows.Forms.DialogResult> showDialog,
        Func<ClipboardResultKind, ClipboardEditTarget, Task> paste)
    {
        this.paste = paste;
        ThreadHelper.ThrowIfNotOnUIThread();
        this.manager = manager;
        this.selection = selection;
        this.adapters = adapters;
        this.undo = undo;
        this.tasks = tasks;
        this.options = options;
        metadata.Enabled = options.QuickSqlCatalog;
        metadata.CacheMinutes = options.Input.CacheMinutes;
        options.InputChanged += SettingsChanged;
        options.CatalogChanged += CatalogChanged;
        this.profile = profile;
        this.showDialog = showDialog;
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
        filter.Session?.Dispose();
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
        options.InputChanged -= SettingsChanged;
        options.CatalogChanged -= CatalogChanged;
        metadata.Enabled = false;
        reads.Cancel();
        reads.Dispose();
        shortcuts.Dispose();
        foreach (var view in filters.Keys.ToArray()) OnUnregisterView(view);
    }

    internal bool BeginFields(IVsTextView view, ExpandedSnippet snippet, int start)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!options.QuickSql || !options.Input.NavigateFields || !filters.TryGetValue(view, out var filter) ||
            adapters.GetWpfTextView(view) is not { } textView) return false;
        filter.Session?.Dispose();
        filter.Session = new QuickSqlSession(textView, snippet, start);
        Trace("First field");
        return true;
    }

    internal bool NextField(IVsTextView view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return options.QuickSql && options.Input.NavigateFields && filters.TryGetValue(view, out var filter) &&
            filter.Session?.Navigate(false, false, cycle: true) == true;
    }

    private sealed class Filter : IOleCommandTarget
    {
        private readonly QuickSqlIntegration owner;
        private readonly IVsTextView view;
        internal IOleCommandTarget Next = null!;
        internal QuickSqlSession? Session;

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
            if (group == VSConstants.VSStd2K)
            {
                var command = (VSConstants.VSStd2KCmdID)id;
                try
                {
                    if (Session != null && command is VSConstants.VSStd2KCmdID.TAB or
                        VSConstants.VSStd2KCmdID.BACKTAB or VSConstants.VSStd2KCmdID.CANCEL)
                    {
                        if (owner.options.QuickSql && !owner.shutdown.IsCancellationRequested &&
                            Session.Navigate(command == VSConstants.VSStd2KCmdID.BACKTAB,
                                command == VSConstants.VSStd2KCmdID.CANCEL)) return VSConstants.S_OK;
                        Session.Dispose();
                        Session = null;
                    }
                    if (command == VSConstants.VSStd2KCmdID.TYPECHAR && input != IntPtr.Zero && owner.options.QuickSql &&
                        (owner.options.SurroundSelection || owner.options.Input.ExpandOnSpace) &&
                        System.Runtime.InteropServices.Marshal.GetObjectForNativeVariant(input) is ushort typed)
                    {
                        if (typed == ' ' && owner.options.Input.ExpandOnSpace && owner.TryExpand(view, space: true))
                            return VSConstants.S_OK;
                        if (owner.TrySurround(view, (char)typed)) return VSConstants.S_OK;
                    }
                    if (command == VSConstants.VSStd2KCmdID.TAB && owner.options.Input.ExpandOnTab && owner.TryExpand(view)) return VSConstants.S_OK;
                    if (command == VSConstants.VSStd2KCmdID.BACKTAB && owner.options.Input.ExpandOnTab && owner.TryExpand(view, pick: true)) return VSConstants.S_OK;
                }
                catch (Exception ex)
                {
                    Session?.Dispose();
                    Session = null;
                    LogFailure(ex);
                }
            }
            return Next.Exec(ref group, id, options, input, output);
        }
    }

    internal void PickColumns()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!TryExpand(null, pick: true))
            Status(SettingsAppearance.Text("Поставьте каретку рядом со звёздочкой в SELECT.", "Place the caret next to a SELECT star."));
    }

    private bool TryExpand(IVsTextView? view, bool pick = false, bool space = false)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (shutdown.IsCancellationRequested || !options.QuickSql ||
            !ActiveQueryEditor.TryRead(manager, out var editor, selection))
            return false;
        view ??= editor.View;
        var textView = adapters.GetWpfTextView(view);
        if (textView == null || !ReferenceEquals(textView, adapters.GetWpfTextView(editor.View)) ||
            !textView.HasAggregateFocus || !textView.Selection.IsEmpty ||
            textView.Caret.InVirtualSpace || !editor.TryCaptureCaret(adapters, out var snapshot, out int caret) ||
            snapshot.Length > 256 * 1024) return false;

        int start = Math.Max(0, caret - 1024);
        if (pick && (caret == 0 || snapshot[caret - 1] != '*') &&
            (caret == snapshot.Length || snapshot[caret] != '*')) return false;
        var catalog = shortcuts.Get(options.DataSnippets, options.Input);
        if (!QuickSql.IsCandidate(snapshot.GetText(start, Math.Min(snapshot.Length, caret + 1) - start), caret - start, catalog))
            return false;
        var plan = QuickSql.Plan(snapshot.GetText(), caret, shutdown, catalog);
        Trace(plan?.Action.ToString() ?? "no expansion");
        if (plan == null || (pick && plan.Action != QuickSqlAction.Columns) ||
            space && plan.Action != QuickSqlAction.Snippet ||
            plan.Action == QuickSqlAction.Columns && !options.Input.ExpandStars) return false;
        if (plan.Action == QuickSqlAction.Columns) pick |= options.Input.PickColumns;
        Trace(pick ? "Column Picker" : "Tab");
        if (plan.ClipboardKey is { } key) return BeginPaste(editor, snapshot, caret, plan, key);
        if (options.GenerateGroupBy && plan.GroupBy is { } group) return ApplyText(editor, snapshot, plan, group);
        if (plan.Command is { } kind && !CanGenerate(kind)) return false;
        if (plan.SnippetBody is { } body)
        {
            int offset = plan.Span.StartOffset;
            var expanded = SnippetInsertion.Prepare(body, editor.Path, profile(), snapshot, offset, format: options.Input.FormatTemplates);
            if (!editor.TryApplyEdit(snapshot, offset, plan.Span.Length, expanded.Text,
                "Expand SQL snippet", adapters, undo)) return false;
            if (expanded.Parameters.Count > 0 && options.Input.NavigateFields) BeginFields(view, expanded, offset);
            else SnippetInsertion.Position(textView, expanded, offset);
            return true;
        }

        // Named projections and local declarations do not require a live connection.
        if (plan.Action == QuickSqlAction.Columns && plan.Sources.Count == 0)
        {
            var fields = plan.ResolveColumns(Array.Empty<QuickSqlColumn[]>());
            if (fields == null) return false;
            return ApplyColumns(editor, snapshot, caret, plan, fields, pick, null, null, null);
        }
        if (!options.QuickSqlCatalog || (plan.Action == QuickSqlAction.JoinCondition && !options.SuggestJoins)) return false;
        var active = QuickSqlCatalog.Active(selection);
        Trace(active?.GetType().Name ?? "no connection");
        if (active == null)
        {
            Status(SettingsAppearance.Text("Нет подключения текущей вкладки.", "No active query connection."));
            return true;
        }

        var database = active.Database;
        var session = QuickSqlCatalog.SessionId(active);
        var clone = (DbConnection)((ICloneable)active).Clone();
        tasks.RunAsync(() => ApplyAsync(editor, snapshot, caret, plan, active, clone, database, session, pick))
            .FileAndForget("TSqlFormatter.Ssms/QuickSql");
        return true;
    }

    private readonly TSqlFormatter.Core.Metadata.SqlServerMetadataService metadata = new();
    private CancellationTokenSource reads = new();

    private void SettingsChanged()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        shortcuts.Reset();
        foreach (var filter in filters.Values)
        {
            filter.Session?.Dispose();
            filter.Session = null;
        }
        // Invalidate pending catalog reads even when only column formatting or rules changed.
        CatalogChanged(false);
        metadata.CacheMinutes = options.Input.CacheMinutes;
        metadata.Enabled = options.QuickSqlCatalog;
    }

    private void CatalogChanged(bool enabled)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        metadata.Enabled = enabled;
        if (enabled) return;
        var pending = reads;
        reads = new CancellationTokenSource();
        pending.Cancel();
        pending.Dispose();
    }

    internal void RefreshMetadata()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!options.QuickSqlCatalog || shutdown.IsCancellationRequested)
        {
            Status(SettingsAppearance.Text("Чтение метаданных отключено.", "Catalog access is disabled."));
            return;
        }
        try
        {
            var active = QuickSqlCatalog.Active(selection);
            if (active == null)
            {
                Status(SettingsAppearance.Text("Нет подключения текущей вкладки.", "No active query connection."));
                return;
            }
            var database = active.Database;
            var session = QuickSqlCatalog.SessionId(active);
            var clone = (DbConnection)((ICloneable)active).Clone();
            Status(SettingsAppearance.Text("Чтение метаданных…", "Loading metadata…"));
            tasks.RunAsync(() => RefreshAsync(active, clone, database, session))
                .FileAndForget("TSqlFormatter.Ssms/RefreshMetadata");
        }
        catch (Exception ex)
        {
            LogFailure(ex);
            Status(SettingsAppearance.Text("Подключение недоступно.", "Connection unavailable."));
        }
    }

    private async Task RefreshAsync(DbConnection active, DbConnection clone, string database, Guid? session)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown, reads.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(20, options.Input.TimeoutSeconds)));
            using (clone)
            {
                var catalog = await Task.Run(() => QuickSqlCatalog.ReadAsync(clone, database,
                    (db, ct) => metadata.ReadAsync(db, true, ct), timeout.Token), timeout.Token);
                await tasks.SwitchToMainThreadAsync(shutdown);
                timeout.Token.ThrowIfCancellationRequested();
                if (!options.QuickSqlCatalog || !ReferenceEquals(active, QuickSqlCatalog.Active(selection)) ||
                    session != QuickSqlCatalog.SessionId(active) || !string.Equals(database, active.Database, StringComparison.Ordinal)) return;
                int tables = catalog.Objects.Values.Count(t => t.Kind == "U");
                int views = catalog.Objects.Values.Count(t => t.Kind == "V");
                var message = string.Format(SettingsAppearance.Text("Каталог обновлён. Таблиц {0}, представлений {1}, столбцов {2}, связей {3}, параметров {4}.",
                    "Catalog refreshed. Tables {0}, views {1}, columns {2}, foreign keys {3}, parameters {4}."),
                    tables, views, catalog.Columns.Count, catalog.ForeignKeys.Count, catalog.Parameters.Count);
                Trace("metadata refreshed");
                Status(message);
            }
        }
        catch (OperationCanceledException) when (!metadata.Enabled) { }
        catch (Exception ex) when (!shutdown.IsCancellationRequested)
        {
            await tasks.SwitchToMainThreadAsync(shutdown);
            LogFailure(ex);
            Status(SettingsAppearance.Text("Не удалось обновить метаданные.", "Unable to refresh metadata."));
        }
        catch (OperationCanceledException) { }
    }

    private bool CanGenerate(SqlCommandKind kind)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return options.GenerateCommands &&
            (options.DataSnippets || kind is not (SqlCommandKind.Insert or SqlCommandKind.Update));
    }

    private async Task ApplyAsync(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret, QuickSql plan,
        DbConnection active, DbConnection clone, string database, Guid? session, bool pick)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown, reads.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.Input.TimeoutSeconds));
            void Lookup(bool hit) => Trace(hit ? "catalog hit" : "catalog loaded");
            IReadOnlyList<QuickSqlColumn>? fields = null;
            ExpandedSnippet? command = null;
            bool comments = options.CommandTypes;
            bool declareInputs = options.DeclareInputs;
            JoinSuggestions? joins = null;
            var rules = options.JoinRules;
            var byName = options.JoinByName;
            using (clone)
            {
                if (plan.Action == QuickSqlAction.Command)
                    command = await Task.Run(() => QuickSqlCatalog.ReadAsync(clone, database,
                        (db, ct) => metadata.CommandAsync(db, plan, comments, declareInputs, Lookup, ct), timeout.Token), timeout.Token);
                else if (plan.Action == QuickSqlAction.Columns)
                    fields = await Task.Run(() => QuickSqlCatalog.ReadAsync(clone, database,
                        (db, ct) => metadata.ColumnsAsync(db, plan, Lookup, ct), timeout.Token), timeout.Token);
                else
                    joins = await Task.Run(() => QuickSqlCatalog.ReadAsync(clone, database,
                        (db, ct) => metadata.JoinsAsync(db, plan, rules, byName, Lookup, ct), timeout.Token), timeout.Token);
            }
            await tasks.SwitchToMainThreadAsync(shutdown);
            timeout.Token.ThrowIfCancellationRequested();
            Trace(command != null || fields != null || joins?.Items.Count > 0 ? "resolved" : "no match");
            if (!IsCurrent(editor, snapshot, caret, active, database, session)) return;
            if (plan.Command is { } kind)
            {
                if (!CanGenerate(kind) || comments != options.CommandTypes || declareInputs != options.DeclareInputs) return;
                if (command == null)
                {
                    Status(SettingsAppearance.Text("Нет подходящих метаданных или доступного определения объекта.",
                        "No matching metadata or visible object definition."));
                    return;
                }
                if (ApplyText(editor, snapshot, plan, command.Text) && command.Parameters.Count > 0)
                    BeginFields(editor.View, command, plan.Span.StartOffset);
                return;
            }
            if (fields != null)
            {
                ApplyColumns(editor, snapshot, caret, plan, fields, pick, active, database, session);
                return;
            }
            if (plan.Action != QuickSqlAction.JoinCondition)
            {
                Status(SettingsAppearance.Text("Не удалось определить все столбцы.", "Could not resolve every column."));
                return;
            }

            bool SameOptions() => options.SuggestJoins && options.JoinRules == rules && options.JoinByName == byName;
            if (joins == null || !SameOptions()) return;
            if (joins.ErrorLine > 0)
            {
                Status(SettingsAppearance.Text($"Ошибка в строке {joins.ErrorLine} правил JOIN. Проверьте Quick SQL.",
                    $"Invalid JOIN mapping on line {joins.ErrorLine}. Check Quick SQL options."));
                return;
            }
            if (joins.Items.Count == 0)
            {
                Status(SettingsAppearance.Text("Нет подходящих условий JOIN.", "No matching JOIN conditions."));
                return;
            }

            string? replacement = options.Input.AutoJoin ? joins.Automatic : null;
            if (replacement == null)
            {
                using var picker = new JoinPicker(joins.Items);
                Trace("join picker opened");
                if (showDialog(picker) != System.Windows.Forms.DialogResult.OK || picker.Condition == null) return;
                if (!SameOptions() || !IsCurrent(editor, snapshot, caret, active, database, session, requireFocus: false)) return;
                replacement = picker.Condition;
            }
            Trace(joins.Automatic == null ? "join confirmed" : "join automatic");
            ApplyText(editor, snapshot, plan, replacement);
        }
        catch (OperationCanceledException) when (!metadata.Enabled) { }
        catch (Exception ex) when (!shutdown.IsCancellationRequested)
        {
            await tasks.SwitchToMainThreadAsync(shutdown);
            LogFailure(ex);
            Status(SettingsAppearance.Text("Не удалось получить метаданные.", "Unable to read database metadata."));
        }
        catch (OperationCanceledException) { }
    }

    private bool IsCurrent(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret,
        DbConnection? active, string? database, Guid? session, bool requireFocus = true)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        return options.QuickSql && !shutdown.IsCancellationRequested &&
            ActiveQueryEditor.TryRead(manager, out var current, selection) && ReferenceEquals(current.View, editor.View) &&
            (active == null || (options.QuickSqlCatalog && ReferenceEquals(active, QuickSqlCatalog.Active(selection)) &&
                session == QuickSqlCatalog.SessionId(active) && string.Equals(database, active.Database, StringComparison.Ordinal))) &&
            current.TryCaptureCaret(adapters, out var latest, out var position) &&
            ReferenceEquals(snapshot, latest) && position == caret &&
            adapters.GetWpfTextView(current.View) is { IsClosed: false, Selection.IsEmpty: true } view &&
            (!requireFocus || view.HasAggregateFocus);
    }

    private bool ApplyColumns(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret, QuickSql plan,
        IReadOnlyList<QuickSqlColumn> fields, bool pick, DbConnection? active, string? database, Guid? session)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var settings = profile();
        int start = plan.Span.StartOffset;
        int offset = start - snapshot.GetLineFromPosition(start).Start.Position;
        bool qualify = options.Input.ColumnPrefixes;
        bool? stack = options.Input.ColumnLayout switch { "Inline" => false, "Stack" => true, _ => null };
        string text;
        if (pick)
        {
            using var picker = new ColumnPicker(fields, stack ?? QuickSqlColumn.Stack(settings, offset, fields), qualify);
            Trace("picker opened");
            if (showDialog(picker) != System.Windows.Forms.DialogResult.OK) return true;
            // The modal form can close before SSMS restores keyboard focus. Still require the
            // original view, snapshot, caret, empty selection, database and connection session.
            if (!IsCurrent(editor, snapshot, caret, active, database, session, requireFocus: false))
            {
                Trace("picker context changed");
                return true;
            }
            text = picker.Render(settings, offset);
        }
        else text = QuickSqlColumn.Render(fields, qualify, settings, offset, stack);
        return ApplyText(editor, snapshot, plan, text);
    }

    private bool ApplyText(ActiveQueryEditor editor, ITextSnapshot snapshot, QuickSql plan, string replacement)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var span = plan.Span;
        var view = adapters.GetWpfTextView(editor.View);
        if (view == null || !editor.TryApplyEdit(snapshot, span.StartOffset, span.Length, replacement, "Expand SQL", adapters, undo))
            return false;
        view.Caret.MoveTo(new SnapshotPoint(view.TextBuffer.CurrentSnapshot, span.StartOffset + replacement.Length));
        Trace("applied");
        return true;
    }

    private static void LogFailure(Exception ex) =>
        ActivityLog.LogWarning("T-SQL Formatter SSMS", "Quick SQL: " + ex.GetType().Name);

    private void Status(string text)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (dte != null) dte.StatusBar.Text = "Quick SQL: " + text;
    }
}
