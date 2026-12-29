using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Metadata;

/// <summary>One configured line describes an entire relationship, never a SQL fragment to paste.</summary>
public sealed class JoinRule
{
    internal int Line { get; }
    internal string Left { get; }
    internal string Right { get; }
    internal List<(string Left, string Right)> Pairs { get; } = new();

    private JoinRule(int line, string left, string right)
    {
        Line = line;
        Left = left;
        Right = right;
    }

    public static int InvalidLine(string? rules)
    {
        Parse(rules, out int line);
        return line;
    }

    internal static IReadOnlyList<JoinRule> Parse(string? rules, out int errorLine)
    {
        errorLine = 0;
        var valid = new List<JoinRule>();
        if (string.IsNullOrWhiteSpace(rules)) return valid;
        using var lines = new StringReader(rules!);
        int number = 0;
        while (lines.ReadLine() is { } line)
        {
            number++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var rule = line.Length <= 4096 && valid.Count < 256 ? ParseLine(line.Trim(), number) : null;
            if (rule == null)
            {
                errorLine = number;
                return Array.Empty<JoinRule>();
            }
            valid.Add(rule);
        }
        return valid;
    }

    private static JoinRule? ParseLine(string input, int number)
    {
        const string prefix = "SELECT 1 WHERE ";
        var result = new ScriptDomSqlParser().Parse(prefix + input, SqlDialectVersion.Auto);
        if (!result.ParseSucceeded || result.Root is not TSqlScript script ||
            script.Batches.Count != 1 || script.Batches[0].Statements.Count != 1 ||
            script.Batches[0].Statements[0] is not SelectStatement { QueryExpression: QuerySpecification query } ||
            query.WhereClause?.SearchCondition is not { } expression ||
            expression.StartOffset != prefix.Length || expression.FragmentLength != input.Length) return null;

        JoinRule? rule = null;
        bool Add(BooleanExpression term)
        {
            if (term is BooleanBinaryExpression { BinaryExpressionType: BooleanBinaryExpressionType.And } both)
                return Add(both.FirstExpression) && Add(both.SecondExpression);
            if (term is not BooleanComparisonExpression { ComparisonType: BooleanComparisonType.Equals } comparison ||
                comparison.FirstExpression is not ColumnReferenceExpression a ||
                comparison.SecondExpression is not ColumnReferenceExpression b ||
                a.MultiPartIdentifier?.Identifiers is not { Count: 3 } left ||
                b.MultiPartIdentifier?.Identifiers is not { Count: 3 } right) return false;

            string Table(IList<Identifier> parts) => string.Join(".", parts.Take(2).Select(i =>
                "[" + i.Value.Replace("]", "]]") + "]"));
            var from = Table(left);
            var to = Table(right);
            rule ??= new JoinRule(number, from, to);
            if (from != rule.Left || to != rule.Right || rule.Pairs.Count >= 32) return false;
            rule.Pairs.Add((left[2].Value, right[2].Value));
            return true;
        }

        return Add(expression) ? rule : null;
    }
}
