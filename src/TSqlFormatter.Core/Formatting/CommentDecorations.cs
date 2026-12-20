using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class CommentDecorations
{
    internal const string Key = "layout.normalizeCommentDecorations";
    private static readonly Regex Ruler = new(@"^--[ \t]*-{3,}[ \t]*$", RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(
        @"^--[ \t]*-+[ \t]+(?<text>\p{L}[\p{L}\p{Nd} ]*?)(?<end>[ \t]+-{3,})?[ \t]*$",
        RegexOptions.CultureInvariant);
    private static readonly Regex Prose = new(@"^\p{L}[\p{L}\p{Nd}.]*[ \t]+[\p{L}\p{Nd}]", RegexOptions.CultureInvariant);
    private static readonly Regex Legend = new(@"^[0-9]+[ \t]*=[ \t]*\p{L}+[ \t]+\p{L}", RegexOptions.CultureInvariant);
    private static readonly Regex Prefix = new(@"^(?<indent>[ \t]*)(?<stars>\*{1,2})[ \t]+(?<text>\S.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex SqlPrefix = new(
        @"^(?:SELECT|FROM|JOIN|INNER|LEFT|RIGHT|FULL|CROSS|WHERE|AND|OR|ON|AS|INSERT|UPDATE|DELETE|MERGE|SET|RETURN|EXEC|EXECUTE|ALTER|CREATE|DECLARE|IF|BEGIN|END|VALUES|ORDER|GROUP|GO|UNION|WITH|USE|PRINT|DROP|TRUNCATE|HAVING|WHEN)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool MayApply(string source, FormattingOptions options) =>
        NativeRules.Get(options, Key).Boolean && (source.Contains("--") || source.Contains("/*"));

    internal static bool IsRuler(string text) => Ruler.IsMatch(text);

    internal static IEnumerable<TextEdit> Plan(SqlParseResult parsed, FormattingOptions options, ISqlParser parser,
        CancellationToken cancellationToken, SqlTextSpan? scope, List<FormatterDiagnostic>? notices)
    {
        var spans = SqlSyntaxPolicy.ProtectedSpans(parsed, options, force: true);
        var tokens = parsed.Tokens.Where(t => t.TokenType != TSqlTokenType.WhiteSpace).ToArray();
        for (int i = 0; i < tokens.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var token = tokens[i];
            if (!IsComment(token)) continue;
            var span = new SqlTextSpan(token.Offset, token.Text.Length);
            if (scope is { } selection && (span.StartOffset < selection.StartOffset || span.EndOffset > selection.EndOffset)) continue;
            if (spans.Any(p => CommentFormatting.Overlaps(p, span)) || CommentGroups.IsSpecial(token)) continue;
            string? replacement = null;
            if (token.TokenType == TSqlTokenType.MultilineComment)
            {
                replacement = FormatBlock(token.Text);
            }
            else if (IsRuler(token.Text))
            {
                replacement = "-- " + new string('=', token.Text.TrimEnd(' ', '\t').Length - 3);
            }
            else
            {
                var heading = Heading.Match(token.Text);
                var title = heading.Groups["text"].Value;
                if (heading.Success && !SqlPrefix.IsMatch(title)
                    && (Prose.IsMatch(title) || heading.Groups["end"].Success))
                {
                    replacement = "-- " + title;
                }
                else if (i > 0 && !IsComment(tokens[i - 1]) && tokens[i - 1].Line == token.Line &&
                    (i + 1 == tokens.Length || !IsComment(tokens[i + 1])))
                {
                    var body = token.Text.Substring(2).Trim(' ', '\t');
                    if (body.Length > 1 && body[0] == '-' && IsSubtractOperand(body, parsed.RequestedDialect, parser, cancellationToken))
                        replacement = "/* " + body + " */";
                }
            }

            if (replacement is not null)
                yield return new TextEdit(span, replacement);
            else if (notices is not null && LooksDecorated(token))
                notices.Add(new FormatterDiagnostic("TSF3121",
                    "The dashes or asterisks could be part of the comment text or code.",
                    FormatterDiagnosticSeverity.Info, span));
        }
    }

    private static bool IsComment(TSqlParserToken token) =>
        token.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;

    private static bool LooksDecorated(TSqlParserToken token) => token.TokenType == TSqlTokenType.SingleLineComment
        ? token.Text.Substring(2).TrimStart(' ', '\t').StartsWith("-", StringComparison.Ordinal)
        : token.Text.Substring(2, token.Text.Length - 4).TrimStart().StartsWith("*", StringComparison.Ordinal);

    private static bool IsSubtractOperand(string body, SqlDialectVersion dialect, ISqlParser parser,
        CancellationToken cancellationToken)
    {
        var operand = parser.Parse("SELECT " + body + ";", dialect, cancellationToken);
        return operand.ParseSucceeded && operand.Root is TSqlScript script && script.Batches.Count == 1
            && script.Batches[0].Statements.Count == 1 && script.Batches[0].Statements[0] is SelectStatement statement
            && statement.QueryExpression is QuerySpecification { FromClause: null } query && query.SelectElements.Count == 1
            && query.SelectElements[0] is SelectScalarExpression { ColumnName: null, Expression: UnaryExpression
                { UnaryExpressionType: UnaryExpressionType.Negative, Expression: ColumnReferenceExpression or VariableReference } } item
            && item.FragmentLength == body.Length
            && !operand.Tokens.Any(IsComment);
    }

    private static string? FormatBlock(string text)
    {
        var lines = Regex.Split(text.Substring(2, text.Length - 4), @"(\r\n|\n|\r)");
        if (lines.Length < 5 || !string.IsNullOrWhiteSpace(lines[0]) || !string.IsNullOrWhiteSpace(lines[lines.Length - 1]))
            return null;
        if (lines.Any(line => CommentGroups.IsDirective(line.TrimStart(' ', '\t', '*', '-')))) return null;
        var prefixed = new List<(int Index, Match Prefix)>();
        for (int i = 2; i < lines.Length - 1; i += 2)
        {
            var match = Prefix.Match(lines[i]);
            if (!match.Success) break;
            prefixed.Add((i, match));
        }
        if (prefixed.Count == 0) return null;
        var marker = prefixed[0].Prefix.Groups["stars"].Value;
        var payloads = prefixed.Select(line => line.Prefix.Groups["text"].Value).ToArray();
        if (prefixed.Any(line => line.Prefix.Groups["stars"].Value != marker)
            || payloads.Any(line => line.IndexOfAny(new[] { '*', '`' }) >= 0 || SqlPrefix.IsMatch(line)))
            return null;
        // A single star may be a Markdown list or a multiplication. Only the
        // complete numbered legend is recognized in that style.
        if (marker == "*" && (prefixed.Count < 2 || prefixed.Count * 2 + 3 != lines.Length
                || !payloads.All(line => Legend.IsMatch(line)))) return null;
        if (marker == "**" && !payloads.All(line => Prose.IsMatch(line))) return null;
        foreach (var (index, match) in prefixed)
            lines[index] = match.Groups["indent"].Value + match.Groups["text"].Value;
        return "/*" + string.Concat(lines) + "*/";
    }
}
