using System;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.IdeShared;

internal static class SnippetInsertion
{
    internal static ExpandedSnippet Prepare(string body, string path, FormattingOptions defaults,
        ITextSnapshot snapshot, int start, int selectedLength = 0, bool format = true)
    {
        var selected = snapshot.GetText(start, selectedLength);
        var line = snapshot.GetLineFromPosition(start);
        var prefix = snapshot.GetText(line.Start.Position, start - line.Start.Position);
        var indent = prefix.Substring(0, prefix.Length - prefix.TrimStart(' ', '\t').Length);
        string? ending = line.LineBreakLength > 0 ? line.GetLineBreakText() : null;
        var options = defaults;
        try
        {
            var resolved = new SqlFormatterConfigurationResolver().ResolveForSqlFile(path, defaults);
            if (resolved.Succeeded) options = resolved.Options!;
            return SnippetFormatting.Prepare(body, options, selected, indent, ending, format);
        }
        catch (Exception ex) when (ex is System.IO.IOException or ArgumentException or InvalidOperationException
            or UnauthorizedAccessException or NotSupportedException)
        {
            return SnippetExpander.Expand(body, selected);
        }
    }

    internal static void Position(IWpfTextView view, ExpandedSnippet snippet, int start)
    {
        view.Selection.Clear();
        view.Caret.MoveTo(new SnapshotPoint(view.TextSnapshot, start + (snippet.Cursor ?? snippet.Text.Length)));
        view.Caret.EnsureVisible();
    }
}
