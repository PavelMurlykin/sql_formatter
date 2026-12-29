using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

public enum SqlCommandKind { Insert, Update, Execute, Procedure, View, Function, Trigger }

public sealed partial class QuickSql
{
    public SqlCommandKind? Command { get; private set; }
    public string? GroupBy { get; private set; }

    private static readonly string[] CommandPrefixes = { "insert", "update", "exec", "alter" };

    private static bool CommandCandidate(string sql, int caret)
    {
        if (caret == 0 || char.IsWhiteSpace(sql[caret - 1]) ||
            caret < sql.Length && !char.IsWhiteSpace(sql[caret]) && sql[caret] != ';') return false;
        int length = Math.Min(1024, caret);
        return CommandPrefixes.Any(word =>
            sql.LastIndexOf(word, caret - 1, length, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    // Only accept a bare target in a standalone statement. Do not consume arguments,
    // a hand-written predicate or comments inside the text that would be replaced.
    private static QuickSql? PlanCommand(string sql, int caret, CancellationToken token)
    {
        using var reader = new StringReader(sql);
        var stream = new TSql180Parser(true).GetTokenStream(reader, out var errors);
        if (errors.Count != 0) return null;
        // ALTER includes the rest of the batch in the module definition.
        bool batchHasStatement = false;
        bool afterSemicolon = false;
        bool batchContinues = false;
        var statement = new List<TSqlParserToken>(6);
        foreach (var t in stream)
        {
            token.ThrowIfCancellationRequested();
            if (t.TokenType is TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile) continue;
            if (t.Offset >= caret)
            {
                if (t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment) continue;
                if (t.TokenType == TSqlTokenType.Go) break;
                if (afterSemicolon)
                {
                    batchContinues = true;
                    break;
                }
                if (t.TokenType != TSqlTokenType.Semicolon) return null;
                afterSemicolon = true;
                continue;
            }
            if (t.TokenType == TSqlTokenType.Use) return null;
            if (t.TokenType is TSqlTokenType.Semicolon or TSqlTokenType.Go)
            {
                batchHasStatement = t.TokenType == TSqlTokenType.Semicolon;
                statement.Clear();
            }
            else if (statement.Count != 0 || t.TokenType is not (TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
            {
                // Retain one overflow token to disqualify long statements.
                if (statement.Count < 6) statement.Add(t);
            }
        }
        if (statement.Count is < 2 or > 5) return null;
        var last = statement[statement.Count - 1];
        if (last.Offset + last.Text.Length != caret) return null;
        string Word(int index) => statement[index].Text.ToUpperInvariant();
        int nameStart = 1;
        SqlCommandKind kind;
        switch (Word(0))
        {
            case "INSERT":
                kind = SqlCommandKind.Insert;
                if (Word(1) == "INTO") nameStart++;
                break;
            case "UPDATE": kind = SqlCommandKind.Update; break;
            case "EXEC": case "EXECUTE": kind = SqlCommandKind.Execute; break;
            case "ALTER":
                if (batchHasStatement || batchContinues) return null;
                nameStart++;
                switch (Word(1))
                {
                    case "PROC": case "PROCEDURE": kind = SqlCommandKind.Procedure; break;
                    case "VIEW": kind = SqlCommandKind.View; break;
                    case "FUNCTION": kind = SqlCommandKind.Function; break;
                    case "TRIGGER": kind = SqlCommandKind.Trigger; break;
                    default: return null;
                }
                break;
            default: return null;
        }
        if (statement.Count - nameStart is not (1 or 3)) return null;
        if (statement.Count - nameStart == 3 && statement[nameStart + 1].TokenType != TSqlTokenType.Dot) return null;
        var names = new List<string>();
        for (int i = nameStart; i < statement.Count; i += 2)
        {
            if (statement[i].TokenType is not (TSqlTokenType.Identifier or TSqlTokenType.QuotedIdentifier)) return null;
            var name = Identifier.DecodeIdentifier(statement[i].Text, out _);
            if (name.Length is 0 or > 128 || name[0] is '#' or '@' || name.Any(char.IsControl)) return null;
            names.Add(Identifier.EncodeIdentifier(name));
        }
        var source = new QuickSqlSource(string.Join(".", names));
        return new QuickSql(QuickSqlAction.Command, new SqlTextSpan(statement[0].Offset, caret - statement[0].Offset),
            new[] { source }) { Command = kind };
    }

    private static readonly HashSet<string> Aggregates = new(StringComparer.OrdinalIgnoreCase)
    {
        "AVG", "CHECKSUM_AGG", "COUNT", "COUNT_BIG", "GROUPING", "GROUPING_ID", "MAX", "MIN", "STDEV",
        "STDEVP", "STRING_AGG", "SUM", "VAR", "VARP", "APPROX_COUNT_DISTINCT", "APPROX_PERCENTILE_CONT",
        "APPROX_PERCENTILE_DISC", "JSON_ARRAYAGG", "JSON_OBJECTAGG"
    };

    private static string? GroupColumns(string sql, int start, int caret, CancellationToken token)
    {
        var input = sql.Remove(start, caret - start).Insert(start, "GROUP BY 1");
        var parsed = new ScriptDomSqlParser().Parse(input, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script) return null;
        var walker = new SqlFragmentWalker();
        var query = walker.Walk(script, token).OfType<QuerySpecification>()
            .FirstOrDefault(q => q.GroupByClause?.StartOffset == start);
        if (query?.FromClause == null) return null;

        var expressions = new List<string>();
        foreach (var item in query.SelectElements)
        {
            if (item is not SelectScalarExpression scalar) return null;
            var expr = scalar.Expression;
            var nodes = walker.Walk(expr, token);
            if (nodes.Any(n => n is ScalarSubquery or OverClause)) return null;
            var calls = nodes.OfType<FunctionCall>()
                .Where(f => f.CallTarget == null && Aggregates.Contains(f.FunctionName.Value)).ToArray();
            if (calls.Length != 0)
            {
                // A column outside the aggregate in a mixed expression needs manual grouping.
                if (nodes.OfType<ColumnReferenceExpression>().Any(c => !calls.Any(f =>
                    f.StartOffset <= c.StartOffset && c.StartOffset < f.StartOffset + f.FragmentLength))) return null;
                continue;
            }
            if (!nodes.OfType<ColumnReferenceExpression>().Any()) continue;
            var expression = sql.Substring(expr.StartOffset, expr.FragmentLength);
            if (!expressions.Contains(expression)) expressions.Add(expression);
        }
        return expressions.Count == 0 ? null : "GROUP BY " + string.Join(", ", expressions);
    }
}
