using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Formatting;

/// <summary>Remove only grouping around atomic defaults and a window function used as a factor.</summary>
internal static class ScalarParentheses
{
    public static string RemoveSafe(SqlParseResult parsed, FormattingOptions options, ISqlParser parser,
        CancellationToken cancellationToken, SqlTextSpan? allowedSpan)
    {
        var walker = new SqlFragmentWalker();
        var nodes = walker.Walk(parsed.Root!, cancellationToken);
        var protectedSpans = SqlSyntaxPolicy.ProtectedSpans(parsed, options);
        var removed = new HashSet<int>();
        var edits = new List<TextEdit>();
        foreach (var node in nodes)
        {
            if (node is DefaultConstraintDefinition { Expression: ParenthesisExpression value })
                Unwrap(value, IsAtomicDefault);
            else if (node is BinaryExpression { BinaryExpressionType: BinaryExpressionType.Multiply,
                FirstExpression: ParenthesisExpression factor })
                Unwrap(factor, e => e is FunctionCall { OverClause.OrderByClause: not null } call && IsCall(call, "ROW_NUMBER"));
        }
        if (edits.Count == 0) return parsed.Source;
        var text = KeywordCasing.Apply(parsed.Source, edits.OrderBy(e => e.Span.StartOffset).ToArray(), cancellationToken);
        var after = parser.Parse(text, parsed.RequestedDialect, cancellationToken);
        if (!after.ParseSucceeded) return parsed.Source;

        // Compare both token text (including literals and comments) and the
        // extent of every remaining AST node in the same token coordinates.
        var expected = parsed.Tokens.Where((_, index) => !removed.Contains(index));
        if (!Significant(expected).SequenceEqual(Significant(after.Tokens))) return parsed.Source;
        var actual = walker.Walk(after.Root!, cancellationToken);
        return Shape(nodes, parsed.Tokens, removed).SequenceEqual(Shape(actual, after.Tokens, null))
            ? text : parsed.Source;

        void Unwrap(ParenthesisExpression outer, Func<ScalarExpression, bool> accepts)
        {
            int end = outer.StartOffset + outer.FragmentLength;
            if (allowedSpan is { } span && (outer.StartOffset < span.StartOffset || end > span.EndOffset)) return;
            if (protectedSpans.Any(p => p.StartOffset < end && outer.StartOffset < p.EndOffset)) return;
            ScalarExpression inner = outer;
            while (inner is ParenthesisExpression pair) inner = pair.Expression;
            if (!accepts(inner)) return;
            for (int i = outer.FirstTokenIndex; i <= outer.LastTokenIndex; i++)
                if (parsed.Tokens[i].TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment) return;
            for (ScalarExpression item = outer; item is ParenthesisExpression pair; item = pair.Expression)
            {
                removed.Add(pair.FirstTokenIndex);
                removed.Add(pair.LastTokenIndex);
            }
            var prefix = outer.StartOffset > 0 && char.IsLetterOrDigit(parsed.Source[outer.StartOffset - 1]) ? " " : "";
            var suffix = end < parsed.Source.Length && char.IsLetterOrDigit(parsed.Source[end]) ? " " : "";
            edits.Add(new TextEdit(new SqlTextSpan(outer.StartOffset, outer.FragmentLength),
                prefix + parsed.Source.Substring(inner.StartOffset, inner.FragmentLength) + suffix));
        }
    }

    private static bool IsAtomicDefault(ScalarExpression expression) => expression switch
    {
        IntegerLiteral or NumericLiteral or StringLiteral => true,
        FunctionCall call => IsCall(call, "HOST_NAME"),
        ConvertCall { DataType: SqlDataTypeReference { SqlDataTypeOption: SqlDataTypeOption.Date },
            Parameter: FunctionCall clock, Style: null } => IsCall(clock, "GETDATE"),
        _ => false
    };

    private static bool IsCall(FunctionCall call, string name) =>
        call.CallTarget is null && call.Parameters.Count == 0 && call.FunctionName.QuoteType == QuoteType.NotQuoted
        && name.Equals(call.FunctionName.Value, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(TSqlTokenType, string)> Significant(IEnumerable<TSqlParserToken> tokens) =>
        tokens.Where(t => t.TokenType != TSqlTokenType.WhiteSpace).Select(t => (t.TokenType, t.Text));

    private static IEnumerable<(Type, int, int)> Shape(IReadOnlyList<TSqlFragment> nodes,
        IReadOnlyList<TSqlParserToken> tokens, HashSet<int>? removed)
    {
        var positions = new int[tokens.Count + 1];
        for (int i = 0; i < tokens.Count; i++)
            positions[i + 1] = positions[i] + (tokens[i].TokenType == TSqlTokenType.WhiteSpace || removed?.Contains(i) == true ? 0 : 1);
        foreach (var node in nodes)
        {
            if (node is ParenthesisExpression && removed?.Contains(node.FirstTokenIndex) == true) continue;
            yield return (node.GetType(), node.FirstTokenIndex < 0 ? -1 : positions[node.FirstTokenIndex],
                positions[node.LastTokenIndex + 1]);
        }
    }
}
