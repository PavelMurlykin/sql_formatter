using System.Text;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class SqlWhitespace
{
    internal static string ExpandTabs(string text, int column, int size)
    {
        if (text.IndexOf('\t') < 0 || size <= 0) return text;
        var output = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch == '\t')
            {
                var count = size - column % size;
                output.Append(' ', count);
                column += count;
            }
            else
            {
                output.Append(ch);
                column = ch is '\r' or '\n' ? 0 : column + 1;
            }
        }
        return output.ToString();
    }

    // EditorConfig applies to gaps. A comment, quoted identifier or literal
    // spanning several lines is a single token and is never trimmed here.
    internal static string TrimLineEnds(SqlParseResult parsed, FormattingOptions options, CancellationToken cancellationToken)
    {
        var edits = new List<TextEdit>();
        var spans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        var source = parsed.Source;
        foreach (var token in parsed.Tokens)
        {
            if (token.TokenType != TSqlTokenType.WhiteSpace || IsProtected(token, spans)) continue;
            var end = token.Offset + token.Text.Length;
            var value = Regex.Replace(token.Text, @"(?<![ \t])[ \t]+(?=[\r\n])", "");
            if (end == source.Length || source[end] is '\r' or '\n') value = value.TrimEnd(' ', '\t');
            if (value != token.Text) edits.Add(new TextEdit(new SqlTextSpan(token.Offset, token.Text.Length), value));
        }
        return edits.Count == 0 ? source : KeywordCasing.Apply(source, edits, cancellationToken);
    }

    // Used both by the writer and by token validation. No other change to a
    // comment is permitted, including edits to ordinary spaces between words.
    internal static IReadOnlyList<TextEdit> TokenEdits(SqlParseResult parsed, FormattingOptions options,
        CancellationToken cancellationToken, bool joinGaps = false, SqlTextSpan? selection = null)
    {
        var casing = KeywordCasing.GetEdits(parsed, options, cancellationToken);
        var normalize = NativeRules.Get(options, "layout.normalizeCommentWhitespace").Boolean;
        var formatDecorations = NativeRules.Get(options, CommentDecorations.Key).Boolean;
        var merge = MergeConditionComments.MayApply(parsed.Source, options)
            ? MergeConditionComments.GetEdits(parsed, options, cancellationToken, joinGaps, selection) : null;
        if (!normalize && merge is not { Count: > 0 }) return casing;
        var spans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        var edits = new List<TextEdit>();
        foreach (var token in parsed.Tokens)
        {
            if (token.TokenType is not (TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
                || IsProtected(token, spans)) continue;
            if (merge != null && merge.TryGetValue(token.Offset, out var replacement))
            {
                if (replacement != null) edits.Add(replacement);
                continue;
            }
            // Inserting a space in a dash ruler would widen it before it is
            // converted to equals signs.
            if (!normalize || formatDecorations && token.TokenType == TSqlTokenType.SingleLineComment
                && CommentDecorations.IsRuler(token.Text)) continue;
            var value = NormalizeComment(token, options.Indent);
            if (value != token.Text)
                edits.Add(new TextEdit(new SqlTextSpan(token.Offset, token.Text.Length), value));
        }
        return edits.Count == 0 ? casing : casing.Concat(edits).OrderBy(e => e.Span.StartOffset).ToArray();
    }

    private static bool IsProtected(TSqlParserToken token, IReadOnlyList<SqlTextSpan> spans) =>
        spans.Any(s => token.Offset >= s.StartOffset && token.Offset < s.EndOffset);

    private static string NormalizeComment(TSqlParserToken token, IndentOptions indent)
    {
        var text = token.Text;
        if (token.TokenType == TSqlTokenType.SingleLineComment)
        {
            int prefix = 2;
            while (prefix < text.Length && text[prefix] == '-') prefix++;
            var content = text.Substring(prefix).Trim(' ', '\t');
            if (content.StartsWith("SQL Prompt", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("--#", StringComparison.Ordinal)
                || content.StartsWith("#region", StringComparison.OrdinalIgnoreCase)
                || content.StartsWith("#endregion", StringComparison.OrdinalIgnoreCase)
                || content.StartsWith("!", StringComparison.Ordinal)
                || content.StartsWith(":", StringComparison.Ordinal)) return text;
            // A ruler needs a separator too. Preserve every dash and avoid a
            // trailing space. The empty comment "--" is already valid.
            if (content.Length == 0 && prefix > 2)
                return "-- " + text.Substring(2, prefix - 2);
            text = text.Substring(0, prefix) + (content.Length == 0 ? "" : " " + content);
        }
        else
        {
            if (text.StartsWith("/*+", StringComparison.Ordinal)) return text;
            text = Regex.Replace(text, @"(?<![ \t])[ \t]+(?=[\r\n])", "");
            if (!indent.UseTabs && text.IndexOf('\t') >= 0)
            {
                text = Regex.Replace(text, @"\A/\* *\t[ \t]*(?=\S)", "/* ");
                text = Regex.Replace(text, @"(?<=\S) *\t[ \t]*\*/\z", " */");
            }
        }
        if (!indent.UseTabs) text = ExpandTabs(text, token.Column - 1, indent.Size);
        return token.TokenType == TSqlTokenType.MultilineComment ? BlockComment(text) : text;
    }

    private static string BlockComment(string text)
    {
        // Keep documentation, directives, empty separators and nested comments intact.
        if (text.Length < 5 || text[2] is '*' or '!' or '#' or ':' || text.IndexOf("/*", 2, StringComparison.Ordinal) >= 0)
            return text;
        var body = text.Substring(2, text.Length - 4);
        if (string.IsNullOrWhiteSpace(body)) return text;
        var newline = body.Contains("\r\n") ? "\r\n" : body.Contains("\n") ? "\n" : "\r";
        if (!body.Contains(newline)) return "/* " + body.Trim(' ', '\t') + " */";

        // Both markers must use the same style. Only adjust whitespace at
        // their boundaries, never split the text on an internal SQL token.
        var first = body.Substring(0, body.IndexOf(newline, StringComparison.Ordinal));
        var last = body.Substring(body.LastIndexOf(newline, StringComparison.Ordinal) + newline.Length);
        bool open = string.IsNullOrWhiteSpace(first), close = string.IsNullOrWhiteSpace(last);
        if (close && !open)
            body = newline + last + body.TrimStart(' ', '\t');
        else if (open && !close)
            body = body.TrimEnd(' ', '\t') + newline;
        else if (!open)
            body = " " + body.Trim(' ', '\t') + " ";
        // Standalone markers count as blank lines. Treat CRLF as a unit.
        var lines = body.Split(new[] { newline }, StringSplitOptions.None);
        var kept = new List<string>(lines.Length);
        int blanks = 0;
        foreach (var line in lines)
        {
            blanks = string.IsNullOrWhiteSpace(line) ? blanks + 1 : 0;
            if (blanks <= 2) kept.Add(line);
        }
        if (blanks > 2) kept[kept.Count - 1] = lines[lines.Length - 1];
        body = string.Join(newline, kept);
        return "/*" + body + "*/";
    }
}
