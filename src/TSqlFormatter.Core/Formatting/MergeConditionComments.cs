using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class MergeConditionComments
{
    internal const string Key = "layout.mergeConditionComments";

    internal static bool MayApply(string source, FormattingOptions options) =>
        NativeRules.Get(options, Key).Choice == "inlineBlock"
        && source.IndexOf("--", StringComparison.Ordinal) >= 0
        && source.IndexOf("MATCHED", StringComparison.OrdinalIgnoreCase) >= 0;

    // Key by the original comment offset. The writer also joins the two gaps.
    // Validation replays the comment alone, leaving both neighbour tokens intact.
    internal static Dictionary<int, TextEdit?> GetEdits(SqlParseResult parsed, FormattingOptions options,
        CancellationToken cancellationToken, bool joinGaps, SqlTextSpan? selection = null,
        List<FormatterDiagnostic>? notices = null)
    {
        var edits = new Dictionary<int, TextEdit?>();
        if (parsed.Root is null || !MayApply(parsed.Source, options)) return edits;
        var source = parsed.Source;
        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options, force: true);
        foreach (var branch in new SqlFragmentWalker().Walk(parsed.Root, cancellationToken).OfType<MergeActionClause>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (branch.Condition != MergeCondition.Matched || branch.SearchCondition is not { } condition) continue;
            // ScriptDom may point FirstTokenIndex at the condition instead of WHEN.
            // Walk back from the predicate, across any comment following AND.
            var tokens = branch.ScriptTokenStream;
            int i = condition.FirstTokenIndex;
            TSqlParserToken? Previous(bool skipComments = false)
            {
                while (--i >= 0)
                {
                    var t = tokens[i];
                    if (t.TokenType == TSqlTokenType.WhiteSpace) continue;
                    if (skipComments && t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment) continue;
                    return t;
                }
                return null;
            }

            var conjunction = Previous(skipComments: true);
            if (conjunction?.TokenType != TSqlTokenType.And) continue;
            var comment = Previous();
            if (comment?.TokenType != TSqlTokenType.SingleLineComment) continue;
            var matched = Previous();
            var whenToken = Previous();
            if (matched is null || !matched.Text.Equals("MATCHED", StringComparison.OrdinalIgnoreCase)
                || whenToken?.TokenType != TSqlTokenType.When || whenToken.Line != matched.Line
                || matched.Line != comment.Line || conjunction.Line != comment.Line + 1)
            {
                Skip("TSF3101", "Expected one ordinary comment between MATCHED and AND.");
                continue;
            }
            int end = conjunction.Offset + conjunction.Text.Length;
            if (selection is { } span && (whenToken.Offset < span.StartOffset || end > span.EndOffset))
            {
                if (span.StartOffset < end && span.EndOffset > whenToken.Offset)
                    Skip("TSF3105", "Select the whole WHEN MATCHED header through AND to format its comment.");
                continue;
            }
            if (protectedSpans.Any(p => p.StartOffset < end && p.EndOffset > whenToken.Offset))
            {
                Skip("TSF3102", "The MERGE header is protected by SQL Prompt directives.");
                continue;
            }
            var body = comment.Text.Substring(2).Trim(' ', '\t');
            if (body.Length == 0 || body[0] is '-' or '!' or '#' or ':' or '+' or '*' or '$' or '/'
                || body.StartsWith("SQL Prompt", StringComparison.OrdinalIgnoreCase)
                || body.Contains("/*") || body.Contains("*/") || body.EndsWith("*", StringComparison.Ordinal)
                || body.Contains('\t'))
            {
                Skip("TSF3103", "The MERGE comment may contain a directive, hint or block delimiter.");
                continue;
            }
            var block = "/* " + body + " */";
            int start = matched.Offset + matched.Text.Length;
            int left = whenToken.Offset, right = end;
            while (left > 0 && source[left - 1] is not ('\r' or '\n')) left--;
            while (right < source.Length && source[right] is not ('\r' or '\n')) right++;
            var line = source.Substring(left, start - left) + " " + block + " " + source.Substring(conjunction.Offset, right - conjunction.Offset);
            if (SqlWhitespace.ExpandTabs(line, 0, options.Indent.Size).Length > options.General.MaxLineWidth)
            {
                Skip("TSF3104", "The combined MERGE line exceeds the configured width.");
                continue;
            }
            edits.Add(comment.Offset, joinGaps
                ? new TextEdit(new SqlTextSpan(start, conjunction.Offset - start), " " + block + " ")
                : new TextEdit(new SqlTextSpan(comment.Offset, comment.Text.Length), block));

            void Skip(string code, string reason)
            {
                // A skipped directive or hint also keeps its original prefix
                // when general comment whitespace normalization is enabled.
                edits[comment.Offset] = null;
                notices?.Add(new FormatterDiagnostic(code, reason, FormatterDiagnosticSeverity.Info,
                    new SqlTextSpan(comment.Offset, comment.Text.Length)));
            }
        }
        return edits;
    }
}
