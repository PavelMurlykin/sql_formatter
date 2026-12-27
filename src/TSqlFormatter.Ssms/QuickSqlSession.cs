using System;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Ssms;

/// <summary>At most one live insertion per editor view, including insertions from the picker.</summary>
internal sealed class QuickSqlSession : IDisposable
{
    private readonly IWpfTextView view;
    private readonly SnippetNavigation fields;
    private bool ended;

    internal QuickSqlSession(IWpfTextView view, ExpandedSnippet snippet, int start)
    {
        this.view = view;
        fields = new SnippetNavigation(snippet, start);
        SelectField();
        view.TextBuffer.Changed += Changed;
    }

    private void Changed(object sender, TextContentChangedEventArgs args)
    {
        // Changes in a batch use coordinates from the snapshot before that batch.
        for (int i = args.Changes.Count - 1; i >= 0; i--)
        {
            var change = args.Changes[i];
            if (fields.TryChange(change.OldPosition, change.OldLength, change.NewLength)) continue;
            Dispose();
            return;
        }
    }

    internal bool Navigate(bool backward, bool cancel, bool cycle = false)
    {
        if (ended) return false;
        var selection = view.Selection.StreamSelectionSpan.SnapshotSpan;
        if (view.Caret.InVirtualSpace || view.Selection.Mode != TextSelectionMode.Stream ||
            !fields.Contains(selection.Start.Position, selection.End.Position))
        {
            Dispose();
            return false;
        }

        if (cancel || !fields.Move(backward, cycle))
        {
            Dispose();
            view.Selection.Clear();
            if (!cancel) view.Caret.MoveTo(new SnapshotPoint(view.TextSnapshot, fields.End));
            view.Caret.EnsureVisible();
            QuickSqlIntegration.Trace(cancel ? "Escape" : "Finish");
        }
        else
        {
            SelectField();
            QuickSqlIntegration.Trace(backward ? "Previous field" : "Next field");
        }

        return true;
    }

    private void SelectField()
    {
        var field = fields.Current;
        var span = new SnapshotSpan(view.TextSnapshot, field.StartOffset, field.Length);
        view.Selection.Select(span, false);
        view.Caret.MoveTo(span.End);
        view.Caret.EnsureVisible();
    }

    public void Dispose()
    {
        if (ended) return;
        ended = true;
        view.TextBuffer.Changed -= Changed;
    }
}
