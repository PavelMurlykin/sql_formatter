using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using Task = System.Threading.Tasks.Task;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;
using TSqlFormatter.Core.Navigation;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Ssms;

internal sealed partial class QuickSqlIntegration
{
    private readonly Func<ClipboardResultKind, ClipboardEditTarget, Task> paste;

    private bool BeginPaste(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret, QuickSql plan, string key)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var kind = key switch
        {
            "INCL" => ClipboardResultKind.In,
            "NINCL" => ClipboardResultKind.NotIn,
            "INSCL" => ClipboardResultKind.Insert,
            "VALCL" => ClipboardResultKind.Values,
            "TTCL" => ClipboardResultKind.TempTable,
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        bool modify = kind is ClipboardResultKind.Insert or ClipboardResultKind.TempTable;
        if (modify && !options.DataSnippets) return false;
        bool Current()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return (!modify || options.DataSnippets) && IsCurrent(editor, snapshot, caret, null, null, null, requireFocus: false);
        }
        var target = new ClipboardEditTarget(editor.Path, snapshot.GetText(plan.Span.StartOffset, plan.Span.Length),
            Current, text => ApplyText(editor, snapshot, plan, text));
        // Let the Tab command return before opening the existing preview.
        tasks.RunAsync(async () =>
        {
            await Task.Yield();
            await tasks.SwitchToMainThreadAsync(shutdown);
            if (Current()) await paste(kind, target);
        }).FileAndForget("TSqlFormatter.Ssms/PasteResults");
        return true;
    }

    private bool TrySurround(IVsTextView view, char typed)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!CommandsEnabled || !options.SurroundSelection) return false;
        EditorCommand action;
        switch (typed)
        {
            case '(': action = EditorCommand.Parentheses; break;
            case '[': action = EditorCommand.Brackets; break;
            case '\'': action = EditorCommand.QuotedText; break;
            default: return false;
        }
        if (!ActiveQueryEditor.TryRead(manager, out var editor, selection) || !ReferenceEquals(view, editor.View) ||
            adapters.GetWpfTextView(view) is not { IsClosed: false, HasAggregateFocus: true } text ||
            text.Selection.Mode != Microsoft.VisualStudio.Text.Editor.TextSelectionMode.Stream ||
            !editor.TryCaptureSelection(adapters, out var snapshot, out var span) || span.Length > 256 * 1024) return false;
        var replacement = SqlSurround.Wrap(snapshot.GetText(span), action);
        return replacement != null && editor.TryApplyEdit(snapshot, span.Start, span.Length, replacement,
            "Surround SQL selection", adapters, undo);
    }

    internal bool CommandsEnabled
    {
        get
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return options.QuickSql && !shutdown.IsCancellationRequested;
        }
    }

    internal void RunEditorCommand(EditorCommand command)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        tasks.RunAsync(() => EditAsync(command)).FileAndForget("TSqlFormatter.Ssms/QueryEditor");
    }

    private async Task EditAsync(EditorCommand command)
    {
        await tasks.SwitchToMainThreadAsync(shutdown);
        try
        {
            if (!CommandsEnabled || !ActiveQueryEditor.TryRead(manager, out var editor, selection) ||
                adapters.GetWpfTextView(editor.View) is not { IsClosed: false } view ||
                view.Selection.Mode != Microsoft.VisualStudio.Text.Editor.TextSelectionMode.Stream ||
                !editor.TryCaptureCaret(adapters, out var snapshot, out int caret) || snapshot.Length > 256 * 1024) return;
            var selected = view.Selection.StreamSelectionSpan.SnapshotSpan;
            if (!ReferenceEquals(snapshot, selected.Snapshot)) return;
            var targetVersion = new EditorTarget(snapshot, caret, selected.Start.Position, selected.Length);
            bool Current()
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (!CommandsEnabled || view.IsClosed || view.Selection.Mode != Microsoft.VisualStudio.Text.Editor.TextSelectionMode.Stream ||
                    !ActiveQueryEditor.TryRead(manager, out var current, selection) || !ReferenceEquals(editor.View, current.View) ||
                    !current.TryCaptureCaret(adapters, out var latest, out int position)) return false;
                var range = view.Selection.StreamSelectionSpan.SnapshotSpan;
                return ReferenceEquals(range.Snapshot, latest) &&
                    targetVersion.Matches(latest, position, range.Start.Position, range.Length);
            }

            if (command is EditorCommand.SelectStatement or EditorCommand.PreviousStatement or
                EditorCommand.NextStatement or EditorCommand.MatchPair)
            {
                string sql = snapshot.GetText();
                var destination = await Task.Run(() => QueryNavigation.Find(sql, caret, command, shutdown), shutdown);
                await tasks.SwitchToMainThreadAsync(shutdown);
                if (!Current()) return;
                if (destination is not { } target)
                {
                    Status(SettingsAppearance.Text("Подходящий оператор или пара не найдены.", "No matching statement or pair."));
                    return;
                }
                var span = new SnapshotSpan(snapshot, target.StartOffset, target.Length);
                if (command == EditorCommand.SelectStatement) view.Selection.Select(span, false);
                else view.Selection.Clear();
                view.Caret.MoveTo(command == EditorCommand.SelectStatement ? span.End : span.Start);
                view.Caret.EnsureVisible();
                return;
            }

            if (command == EditorCommand.QualifyNames)
            {
                await QualifyAsync(editor, snapshot, caret, snapshot.GetText(), Current);
                return;
            }
            if (selected.IsEmpty)
            {
                Status(SettingsAppearance.Text("Сначала выделите SQL.", "Select some SQL first."));
                return;
            }
            string text = selected.GetText();
            if (command == EditorCommand.SaveSnippet)
            {
                using var dialog = new RenamePromptWindow(SettingsAppearance.Text("Создать сниппет", "Create Snippet"),
                    SettingsAppearance.Text("Сокращение для Tab. Текст сохранится в личных сниппетах.", "Tab shortcut. Saves the selection in your user snippets."),
                    SettingsAppearance.Text("Начните с буквы. Допустимы буквы, цифры и _.", "Start with a letter. Use letters, digits and _."),
                    name => !string.IsNullOrEmpty(name) && name!.Length <= 64 && char.IsLetter(name[0]) &&
                        name.All(c => char.IsLetterOrDigit(c) || c == '_'));
                if (showDialog(dialog) != System.Windows.Forms.DialogResult.OK || !Current()) return;
                if (options.Input.Templates.Any(t => !t.Removed && t.ToSnippet().Triggers.Any(k =>
                    k.Equals(dialog.NewName, StringComparison.OrdinalIgnoreCase))))
                {
                    Status(SettingsAppearance.Text("Сокращение уже используется: ", "Shortcut is already in use: ") + dialog.NewName);
                    return;
                }
                new SnippetStore().SaveSelection(dialog.NewName, text);
                shortcuts.Reset();
                Status(SettingsAppearance.Text("Сниппет сохранён. ", "Snippet saved. ") + dialog.NewName);
                return;
            }
            var line = snapshot.GetLineFromPosition(selected.Start.Position);
            string indent = new string(line.GetText().TakeWhile(c => c is ' ' or '\t').ToArray());
            string eol = line.LineBreakLength == 0 ? Environment.NewLine : line.GetLineBreakText();
            string? edit = await Task.Run(() => SqlSurround.Wrap(text, command, indent, eol, shutdown), shutdown);
            await tasks.SwitchToMainThreadAsync(shutdown);
            if (!Current()) return;
            if (edit == null)
            {
                Status(SettingsAppearance.Text("Проверьте выделение и допустимость обёртки.", "Check the selected SQL and wrapper."));
                return;
            }
            editor.TryApplyEdit(snapshot, selected.Start.Position, selected.Length, edit, "Surround SQL", adapters, undo);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (!shutdown.IsCancellationRequested)
        {
            await tasks.SwitchToMainThreadAsync(shutdown);
            LogFailure(ex);
            Status(SettingsAppearance.Text("Команда не выполнена. Проверьте текст, доступ к каталогу и сокращение.",
                "Command failed. Check the selection, catalog access and shortcut."));
        }
    }

    private async Task QualifyAsync(ActiveQueryEditor editor, ITextSnapshot snapshot, int caret, string sql, Func<bool> current)
    {
        await tasks.SwitchToMainThreadAsync(shutdown);
        if (!options.QuickSqlCatalog || QuickSqlCatalog.Active(selection) is not { } active)
        {
            Status(SettingsAppearance.Text("Нужны подключение и доступ к каталогу.", "Connect and enable catalog access."));
            return;
        }
        var database = active.Database;
        var session = QuickSqlCatalog.SessionId(active);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown, reads.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.Input.TimeoutSeconds));
        var span = await Task.Run(() => QueryNavigation.Find(sql, caret, EditorCommand.QualifyNames, timeout.Token), timeout.Token);
        if (span == null)
        {
            await tasks.SwitchToMainThreadAsync(shutdown);
            if (current()) Status(SettingsAppearance.Text("Нужен оператор текущей базы без USE.", "Choose a statement in the active database without USE."));
            return;
        }
        await tasks.SwitchToMainThreadAsync(shutdown);
        bool SameConnection()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return current() && options.QuickSqlCatalog && !timeout.IsCancellationRequested &&
                ReferenceEquals(active, QuickSqlCatalog.Active(selection)) && QuickSqlCatalog.SessionId(active) == session &&
                string.Equals(database, active.Database, StringComparison.Ordinal);
        }
        if (!SameConnection()) return;
        using var clone = (DbConnection)((ICloneable)active).Clone();
        var range = span.Value;
        string statement = sql.Substring(range.StartOffset, range.Length);
        string? text = await Task.Run(() => QuickSqlCatalog.ReadAsync(clone, database,
            (db, ct) => metadata.QualifyAsync(db, statement, ct), timeout.Token), timeout.Token);
        await tasks.SwitchToMainThreadAsync(shutdown);
        if (!SameConnection()) return;
        if (text == null)
        {
            Status(SettingsAppearance.Text("Нет однозначных имён для уточнения.", "No unambiguous names to qualify."));
            return;
        }
        editor.TryApplyEdit(snapshot, range.StartOffset, range.Length, text, "Qualify SQL names", adapters, undo);
    }
}
