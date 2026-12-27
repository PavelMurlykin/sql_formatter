using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

/// <summary>Absolute field offsets for one insertion. Only edits inside the active field are tracked.</summary>
public sealed class SnippetNavigation
{
    private readonly SqlTextSpan[] fields;
    private int index;
    private int? cursor;
    private int length;

    public SnippetNavigation(ExpandedSnippet snippet, int start)
    {
        if (snippet.Parameters.Count == 0) throw new ArgumentException("No parameters.", nameof(snippet));
        fields = snippet.Parameters.Select(p => new SqlTextSpan(start + p.StartOffset, p.Length)).ToArray();
        cursor = snippet.Cursor.HasValue ? start + snippet.Cursor.Value : null;
        length = start + snippet.Text.Length;
    }

    public SqlTextSpan Current => fields[index];
    public int End => cursor ?? length;

    public bool Contains(int start, int end) => start >= Current.StartOffset && end <= Current.EndOffset;

    public bool TryChange(int start, int oldLength, int newLength)
    {
        if (!Contains(start, start + oldLength)) return false;
        int delta = newLength - oldLength;
        fields[index] = new SqlTextSpan(Current.StartOffset, Current.Length + delta);
        for (int i = index + 1; i < fields.Length; i++)
            fields[i] = new SqlTextSpan(fields[i].StartOffset + delta, fields[i].Length);
        length += delta;
        if (cursor.HasValue && cursor.Value >= start + oldLength) cursor += delta;
        return true;
    }

    public bool Move(bool backward, bool cycle = false)
    {
        if (!backward && !cycle && index == fields.Length - 1) return false;
        index = (index + (backward ? -1 : 1) + fields.Length) % fields.Length;
        return true;
    }
}
