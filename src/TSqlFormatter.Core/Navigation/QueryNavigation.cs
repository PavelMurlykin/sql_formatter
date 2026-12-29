using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Navigation;

public enum EditorCommand
{
    SelectStatement, PreviousStatement, NextStatement, MatchPair, QualifyNames,
    Parentheses, Brackets, QuotedText, TryCatch, Transaction, Cte, Exists, DerivedTable, SaveSnippet
}

/// <summary>All offsets are UTF-16 offsets into the captured editor snapshot.</summary>
public static class QueryNavigation
{
    public static SqlTextSpan? Find(string sql, int caret, EditorCommand action, CancellationToken token = default)
    {
        if (caret < 0 || caret > sql.Length) return null;
        var parsed = new ScriptDomSqlParser().Parse(sql, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script) return null;
        var nodes = new SqlFragmentWalker().Walk(script, token);
        if (action == EditorCommand.MatchPair) return Match(nodes, caret);
        if (action == EditorCommand.QualifyNames && nodes.OfType<UseStatement>().Any(s => s.StartOffset < caret))
            return null;

        var statements = nodes.OfType<TSqlStatement>().OrderBy(s => s.StartOffset)
            .ThenBy(s => s.FragmentLength).GroupBy(s => s.StartOffset).Select(g => g.First()).ToArray();
        var current = statements.Where(s => At(s, caret) || End(s) == caret)
            .OrderByDescending(s => s.StartOffset == caret).ThenBy(s => s.FragmentLength).FirstOrDefault();
        var target = action switch
        {
            EditorCommand.PreviousStatement => statements.LastOrDefault(s => s.StartOffset < (current?.StartOffset ?? caret)),
            EditorCommand.NextStatement => statements.FirstOrDefault(s => s.StartOffset > caret),
            EditorCommand.SelectStatement or EditorCommand.QualifyNames => current,
            _ => null
        };
        return target == null ? null : Span(target);
    }

    private static int End(TSqlFragment node) => node.StartOffset + node.FragmentLength;
    private static bool At(TSqlFragment node, int caret) => node.StartOffset <= caret && caret < End(node);
    private static SqlTextSpan Span(TSqlFragment node) => new(node.StartOffset, node.FragmentLength);

    private static SqlTextSpan? Match(IReadOnlyList<TSqlFragment> nodes, int caret)
    {
        foreach (var insert in nodes.OfType<InsertSpecification>())
        {
            if (insert.InsertSource is not ValuesInsertSource values || values.RowValues.Count == 0 ||
                insert.Columns.Count == 0 || values.RowValues.Any(r => r.ColumnValues.Count != insert.Columns.Count)) continue;
            for (int i = 0; i < insert.Columns.Count; i++)
            {
                if (At(insert.Columns[i], caret) || End(insert.Columns[i]) == caret)
                    return Span(values.RowValues[0].ColumnValues[i]);
                if (values.RowValues.Any(r => At(r.ColumnValues[i], caret) || End(r.ColumnValues[i]) == caret))
                    return Span(insert.Columns[i]);
            }
        }

        // Match AST boundaries, so END in a comment, a string or a nested CASE cannot close the outer block.
        foreach (var node in nodes.Where(n => n is BeginEndBlockStatement or CaseExpression or TryCatchStatement)
            .OrderBy(n => n.FragmentLength))
        {
            var stream = node.ScriptTokenStream;
            int first = node.FirstTokenIndex;
            int last = node.LastTokenIndex;
            if (node is TryCatchStatement)
            {
                foreach (var list in new[] { ((TryCatchStatement)node).TryStatements, ((TryCatchStatement)node).CatchStatements })
                {
                    if (list.Statements.Count == 0) continue;
                    int open = list.FirstTokenIndex - 1;
                    int close = list.LastTokenIndex + 1;
                    while (open >= first && stream[open].TokenType != TSqlTokenType.Begin) open--;
                    while (close <= last && stream[close].TokenType != TSqlTokenType.End) close++;
                    if (open >= first && close <= last && Pair(stream[open], stream[close], caret) is { } pair) return pair;
                }
                continue;
            }
            while (last > first && stream[last].TokenType != TSqlTokenType.End) last--;
            if (last > first && Pair(stream[first], stream[last], caret) is { } found) return found;
        }
        return null;
    }

    private static SqlTextSpan? Pair(TSqlParserToken open, TSqlParserToken close, int caret)
    {
        bool Touches(TSqlParserToken t) => caret >= t.Offset && caret <= t.Offset + t.Text.Length;
        var target = Touches(open) ? close : Touches(close) ? open : null;
        return target == null ? null : new SqlTextSpan(target.Offset, target.Text.Length);
    }
}
