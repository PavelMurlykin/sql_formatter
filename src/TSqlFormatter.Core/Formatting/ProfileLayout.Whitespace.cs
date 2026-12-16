using System.Text;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static partial class ProfileLayout
{
    // Resolve columns after compaction, list alignment and statement separation.
    // Only the gaps between tokens are editable. A literal or a comment can
    // contain whitespace and line breaks that have to survive byte for byte.
    private static string ExpandedWhitespace(SqlParseResult parsed, FormattingOptions options,
        CancellationToken cancellationToken)
    {
        var newline = options.General.Newline;
        var indent = options.Indent.Size;
        var alignComments = NativeRules.Get(options, "layout.alignCommentGroups").Boolean;
        var output = new StringBuilder(parsed.Source.Length);
        var opens = new Stack<(int Column, int Line)>();
        var column = 0;
        var previousColumn = 0;
        var offset = 0;
        var line = 0;
        var closingLine = false;
        TSqlParserToken? previous = null;
        foreach (var token in parsed.Tokens)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (token.TokenType is TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile) continue;
            var gap = NormalizeGap(offset, token.Offset);
            var lastBreak = gap.LastIndexOfAny(LineBreaks);
            var startsLine = lastBreak >= 0 || previous is null;
            if (lastBreak >= 0)
            {
                line++;
                column = 0;
                closingLine = false;
                if (previous?.TokenType == TSqlTokenType.Comma && token.TokenType is not
                    (TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                    output.Append(newline);
                else
                    output.Append(gap, 0, lastBreak + 1);
                gap = gap.Substring(lastBreak + 1);
            }
            if (!options.Indent.UseTabs) gap = SqlWhitespace.ExpandTabs(gap, column, indent);

            var kind = token.TokenType;
            if (kind == TSqlTokenType.RightParenthesis && opens.Count > 0)
            {
                var open = opens.Pop();
                // Each hanging close owns its line. Keep inline expressions
                // together, except for a block comment trapping a closing token.
                if (line != open.Line && (startsLine || closingLine || previous?.TokenType == TSqlTokenType.MultilineComment))
                {
                    if (!startsLine)
                    {
                        output.Append(newline);
                        line++;
                        column = 0;
                    }
                    gap = new string(' ', open.Column);
                    closingLine = true;
                }
            }
            else
            {
                closingLine = false;
                if (startsLine && alignComments && kind == TSqlTokenType.SingleLineComment
                    && previous?.TokenType == TSqlTokenType.SingleLineComment)
                    gap = new string(' ', previousColumn);
                else if (startsLine && alignComments && kind == TSqlTokenType.MultilineComment
                    && ClosingTagColumn(token.Text) is int tag)
                    gap = new string(' ', tag);
                else if (startsLine && opens.Count > 0 && gap.Length <= opens.Peek().Column
                    && kind is not (TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                    gap = new string(' ', opens.Peek().Column + Math.Max(1, indent));
            }

            output.Append(gap);
            column += gap.Length;
            if (kind == TSqlTokenType.LeftParenthesis) opens.Push((column, line));
            previousColumn = column;
            previous = token;
            output.Append(token.Text);
            offset = token.Offset + token.Text.Length;
            var embeddedBreak = token.Text.LastIndexOfAny(LineBreaks);
            if (embeddedBreak >= 0)
            {
                line++;
                column = token.Text.Length - embeddedBreak - 1;
            }
            else column += token.Text.Length;
        }

        output.Append(NormalizeGap(offset, parsed.Source.Length).TrimEnd(' ', '\t'));
        var text = output.ToString();
        return options.General.FinalNewline ? text.TrimEnd('\r', '\n') + newline : text;

        string NormalizeGap(int start, int end)
        {
            var gap = parsed.Source.Substring(start, end - start);
            return gap.IndexOfAny(LineBreaks) < 0 ? gap : Regex.Replace(gap, @"[ \t]*(?:\r\n|\r|\n)", newline);
        }
    }

    private static readonly char[] LineBreaks = { '\r', '\n' };

    // The lines inside a comment form a single immutable token. Anchor a
    // standalone opening marker to its closing marker, not to the SELECT list.
    private static int? ClosingTagColumn(string text)
    {
        var end = text.LastIndexOfAny(LineBreaks);
        if (end < 0 || text.Substring(0, text.IndexOfAny(LineBreaks)).TrimEnd() != "/*") return null;
        var tail = text.Substring(end + 1);
        return tail.TrimStart() == "*/" ? tail.Length - 2 : null;
    }
}
