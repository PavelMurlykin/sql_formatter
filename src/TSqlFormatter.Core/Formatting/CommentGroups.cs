using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

internal static class CommentGroups
{
    internal const string CombineKey = "layout.combineCommentGroups";
    internal const string QuoteProjectionKey = "layout.quoteCommentedStarProjection";

    internal static bool MayApply(string source, FormattingOptions options) =>
        NativeRules.Get(options, CombineKey).Boolean && source.IndexOf("--", StringComparison.Ordinal) >= 0;

    internal static FormattingOptions Disable(FormattingOptions options) => NativeRules.Get(options, CombineKey).Boolean
        ? options.With(rules: options.Rules.With(CombineKey, RuleValue.FromBoolean(false))) : options;

    internal static IReadOnlyList<TextEdit> Plan(SqlParseResult parsed, FormattingOptions options, ISqlParser parser,
        CancellationToken cancellationToken, SqlTextSpan? selection = null, List<FormatterDiagnostic>? notices = null)
    {
        var edits = new List<TextEdit>();
        if (!parsed.ParseSucceeded || !MayApply(parsed.Source, options)) return edits;
        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options, force: true);
        var run = new List<TSqlParserToken>();
        foreach (var token in parsed.Tokens)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (token.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)
                run.Add(token);
            else if (token.TokenType != TSqlTokenType.WhiteSpace)
            {
                AddRun();
                run.Clear();
            }
        }
        AddRun();
        return edits;

        void AddRun()
        {
            var singles = run.Where(t => t.TokenType == TSqlTokenType.SingleLineComment).ToArray();
            if (singles.Length == 0) return;
            bool mixed = singles.Length != run.Count;
            if (!mixed && singles.Length < 3) return;
            var span = new SqlTextSpan(run[0].Offset, End(run[run.Count - 1]) - run[0].Offset);
            if (selection is { } scope && (span.StartOffset < scope.StartOffset || span.EndOffset > scope.EndOffset))
            {
                if (Overlaps(span, scope)) Skip("TSF3111", "Select the whole comment group to combine it.");
                return;
            }
            if (protectedSpans.Any(p => Overlaps(p, span)) || run.Any(IsSpecial))
            {
                Skip("TSF3112", "The comment group contains protected text, a directive or a block delimiter.");
                return;
            }
            var content = singles.Select(t => t.Text.Substring(2).Trim(' ', '\t')).ToArray();
            if (content.Any(string.IsNullOrEmpty))
            {
                Skip("TSF3112", "The comment group contains an empty separator.");
                return;
            }
            // Plan the entire run before adding any edits. A mixed run may have
            // existing blocks whose contents and positions must stay intact.
            if (mixed)
            {
                var replacements = new List<TextEdit>(singles.Length);
                for (int i = 0; i < singles.Length; i++)
                {
                    if (!TryBoundaryContent(content[i], out var body)) return;
                    replacements.Add(new TextEdit(new SqlTextSpan(singles[i].Offset, singles[i].Text.Length), "/* " + body + " */"));
                }
                edits.AddRange(replacements);
            }
            else
            {
                if (content[0][0] == '*')
                {
                    Skip("TSF3113", "The comment starts with an asterisk that belongs to its text.");
                    return;
                }
                if (!TryBoundaryContent(content[content.Length - 1], out var last)) return;
                content[content.Length - 1] = last;
                var block = new StringBuilder("/*");
                var newline = LineBreak(singles[0], singles[1]);
                var markerIndent = new string(' ', singles[0].Column - 1);
                for (int i = 0; i < content.Length; i++)
                {
                    if (i > 0 && singles[i].Line - singles[i - 1].Line > 1) block.Append(newline);
                    block.Append(newline).Append(markerIndent).Append(' ', options.Indent.Size).Append(content[i]);
                }
                block.Append(newline).Append(markerIndent).Append("*/");
                edits.Add(new TextEdit(span, block.ToString()));
            }

            bool TryBoundaryContent(string body, out string replacement)
            {
                replacement = body;
                if (body[0] != '*' && !body.EndsWith("*", StringComparison.Ordinal)) return true;
                if (body[0] != '*' && NativeRules.Get(options, QuoteProjectionKey).Boolean &&
                    IsStarProjection(body, parsed.RequestedDialect, parser, cancellationToken))
                {
                    replacement = "`" + body + "`";
                    return true;
                }
                Skip("TSF3113", "The comment starts or ends with an asterisk that belongs to its text.");
                return false;
            }

            void Skip(string code, string message) =>
                notices?.Add(new FormatterDiagnostic(code, message, FormatterDiagnosticSeverity.Info, span));
        }

        string LineBreak(TSqlParserToken before, TSqlParserToken after)
        {
            var gap = parsed.Source.Substring(End(before), after.Offset - End(before));
            return gap.Contains("\r\n") ? "\r\n" : gap.Contains("\n") ? "\n" : "\r";
        }
    }

    internal static string Apply(string source, FormattingOptions options, ISqlParser parser,
        SqlDialectVersion dialect, CancellationToken cancellationToken, SqlTextSpan? selection = null)
    {
        if (!MayApply(source, options)) return source;
        var parsed = parser.Parse(source, dialect, cancellationToken);
        var edits = Plan(parsed, options, parser, cancellationToken, selection);
        if (edits.Count == 0) return source;
        var output = KeywordCasing.Apply(source, edits, cancellationToken);
        var after = parser.Parse(output, dialect, cancellationToken);
        return SqlTokenSafety.PreservesCommentGroupEdits(parsed, after, options, parser, cancellationToken, selection)
            ? output : source;
    }

    private static bool IsSpecial(TSqlParserToken token)
    {
        bool block = token.TokenType == TSqlTokenType.MultilineComment;
        var body = token.Text.Substring(2, token.Text.Length - (block ? 4 : 2)).TrimStart(' ', '\t');
        var prefix = body.TrimStart('-', ' ', '\t');
        return prefix.StartsWith("SQL Prompt", StringComparison.OrdinalIgnoreCase)
            || prefix.Length != 0 && prefix[0] is '#' or '!' or ':' or '+' or '$'
            || block && body.Length != 0 && body[0] == '*'
            || body.Contains("/*") || body.Contains("*/") || body.Contains('`');
    }

    private static bool IsStarProjection(string body, SqlDialectVersion dialect, ISqlParser parser,
        CancellationToken cancellationToken)
    {
        if (body.IndexOf('`') >= 0 || !body.EndsWith("*", StringComparison.Ordinal)) return false;
        var select = body.StartsWith(",", StringComparison.Ordinal) ? "SELECT 1 " + body : "SELECT " + body;
        var parsed = parser.Parse(select, dialect, cancellationToken);
        return parsed.ParseSucceeded && parsed.Root is TSqlScript script && script.Batches.Count == 1
            && script.Batches[0].Statements.Count == 1 && script.Batches[0].Statements[0] is SelectStatement statement
            && statement.QueryExpression is QuerySpecification query && query.FromClause is null
            && query.SelectElements.LastOrDefault() is SelectStarExpression
            && !parsed.Tokens.Any(t => t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment);
    }

    private static int End(TSqlParserToken token) => token.Offset + token.Text.Length;
    private static bool Overlaps(SqlTextSpan left, SqlTextSpan right) =>
        left.StartOffset < right.EndOffset && right.StartOffset < left.EndOffset;
}
