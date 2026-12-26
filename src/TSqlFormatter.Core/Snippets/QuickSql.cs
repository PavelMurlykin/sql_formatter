using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

public enum QuickSqlAction { SelectFrom, Columns, JoinCondition }

/// <summary>One table occurrence in the FROM clause, including its query-local alias.</summary>
public sealed class QuickSqlSource
{
    internal QuickSqlSource(NamedTableReference table)
    {
        var name = table.SchemaObject;
        var quoted = string.Join(".", name.Identifiers.Select(id => "[" + id.Value.Replace("]", "]]") + "]"));
        ObjectName = quoted;
        Qualifier = (table.Alias ?? name.BaseIdentifier).Value;
    }

    public string ObjectName { get; }
    public string Qualifier { get; }
    internal string Column(string name) => SqlIdentifierText.Format(Qualifier) + "." + SqlIdentifierText.Format(name);
}

/// <summary>One column pair in an FK, oriented from the new JOIN source to an earlier one.</summary>
public sealed class QuickSqlKey
{
    public QuickSqlKey(int constraintId, int earlierSource, string joinedColumn, string earlierColumn)
    {
        ConstraintId = constraintId;
        EarlierSource = earlierSource;
        JoinedColumn = joinedColumn;
        EarlierColumn = earlierColumn;
    }

    public int ConstraintId { get; }
    public int EarlierSource { get; }
    public string JoinedColumn { get; }
    public string EarlierColumn { get; }
}

/// <summary>Describes a single edit without executing the SQL in the editor.</summary>
public sealed class QuickSql
{
    private QuickSql(QuickSqlAction action, SqlTextSpan span, IReadOnlyList<QuickSqlSource> sources)
    {
        Action = action;
        Span = span;
        Sources = sources;
    }

    public QuickSqlAction Action { get; }
    public SqlTextSpan Span { get; }
    public IReadOnlyList<QuickSqlSource> Sources { get; }

    // Called with only a small window around the caret before copying any editor buffer.
    public static bool IsCandidate(string text, int caret)
    {
        if (caret < 0 || caret > text.Length) return false;
        if (caret < text.Length && text[caret] == '*') return true;
        if (caret == 0 || char.IsWhiteSpace(text[caret - 1])) return false;
        if (text[caret - 1] == '*' || IsSsf(text, caret)) return true;
        return text.LastIndexOf("join", caret - 1, caret, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsSsf(string text, int caret) =>
        caret >= 3 && string.Compare(text, caret - 3, "ssf", 0, 3, StringComparison.OrdinalIgnoreCase) == 0;

    public static QuickSql? Plan(string sql, int caret, CancellationToken token = default)
    {
        if (!IsCandidate(sql, caret)) return null;
        token.ThrowIfCancellationRequested();
        if (IsSsf(sql, caret) && IsShortcut(sql, caret))
            return new QuickSql(QuickSqlAction.SelectFrom, new SqlTextSpan(caret - 3, 3), Array.Empty<QuickSqlSource>());

        bool star = (caret < sql.Length && sql[caret] == '*') || (caret > 0 && sql[caret - 1] == '*');
        // A missing ON is deliberately invalid SQL. Parse a private copy and require that
        // the synthetic predicate is the actual search condition of a qualified join.
        const string predicate = " ON 1 = 1";
        string input = star ? sql : sql.Insert(caret, predicate);
        var parsed = new ScriptDomSqlParser().Parse(input, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script) return null;
        var nodes = new SqlFragmentWalker().Walk(script, token);
        if (nodes.Any(n => n is UseStatement && n.StartOffset < caret)) return null;

        var tables = new List<NamedTableReference>();
        SqlTextSpan span;
        string? qualifier = null;
        if (star)
        {
            var query = nodes.OfType<QuerySpecification>().FirstOrDefault(q =>
                q.SelectElements.OfType<SelectStarExpression>().Any(s => AtStar(s, caret)));
            if (query?.FromClause == null) return null;
            var target = query.SelectElements.OfType<SelectStarExpression>().First(s => AtStar(s, caret));
            if (target.Qualifier?.Identifiers.Count > 1) return null;
            qualifier = target.Qualifier?.Identifiers[0].Value;
            if (target.ScriptTokenStream.Skip(target.FirstTokenIndex).Take(target.LastTokenIndex - target.FirstTokenIndex + 1)
                .Any(t => t.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment)) return null;
            span = new SqlTextSpan(target.StartOffset, target.FragmentLength);
            foreach (var table in query.FromClause.TableReferences)
                if (!Collect(table, tables)) return null;
        }
        else
        {
            var join = nodes.OfType<QualifiedJoin>().FirstOrDefault(j =>
                j.SearchCondition.StartOffset == caret + 4 &&
                j.SearchCondition.StartOffset + j.SearchCondition.FragmentLength == caret + predicate.Length);
            if (join?.SecondTableReference is not NamedTableReference right ||
                right.StartOffset + right.FragmentLength != caret || !Collect(join, tables)) return null;
            span = new SqlTextSpan(caret, 0);
        }

        // Do not accidentally bind a CTE or session-local name to a catalog table.
        var ctes = new HashSet<string>(nodes.OfType<CommonTableExpression>().Select(c => c.ExpressionName.Value),
            StringComparer.OrdinalIgnoreCase);
        if (tables.Count == 0 || tables.Count > 64 || tables.Any(t =>
            t.SchemaObject.Identifiers.Count > 2 || t.SchemaObject.BaseIdentifier.Value.StartsWith("#", StringComparison.Ordinal) ||
            (t.SchemaObject.SchemaIdentifier == null && ctes.Contains(t.SchemaObject.BaseIdentifier.Value)))) return null;
        var sources = tables.Select(t => new QuickSqlSource(t)).ToArray();
        if (sources.Select(s => s.Qualifier).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length) return null;
        if (qualifier != null)
        {
            sources = sources.Where(s => string.Equals(s.Qualifier, qualifier, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (sources.Length != 1) return null;
        }
        return new QuickSql(star ? QuickSqlAction.Columns : QuickSqlAction.JoinCondition, span, sources);
    }

    private static bool IsShortcut(string sql, int caret)
    {
        // A token check also excludes multiline comments, quoted names and strings.
        using var reader = new StringReader(sql);
        var tokens = new TSql180Parser(true).GetTokenStream(reader, out _);
        TSqlParserToken? previous = null;
        foreach (var token in tokens)
        {
            if (token.Offset > caret - 3) break;
            if (token.Offset == caret - 3)
                return token.TokenType == TSqlTokenType.Identifier && token.Text.Length == 3 &&
                    (previous == null || previous.TokenType is TSqlTokenType.Semicolon or TSqlTokenType.Go or TSqlTokenType.Begin);
            if (token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))
                previous = token;
        }
        return false;
    }

    private static bool AtStar(SelectStarExpression star, int caret) =>
        caret == star.StartOffset + star.FragmentLength || caret == star.StartOffset + star.FragmentLength - 1;

    private static bool Collect(TableReference table, List<NamedTableReference> tables)
    {
        switch (table)
        {
            case NamedTableReference named:
                tables.Add(named);
                return true;
            case JoinTableReference join:
                return Collect(join.FirstTableReference, tables) && Collect(join.SecondTableReference, tables);
            case JoinParenthesisTableReference nested:
                return Collect(nested.Join, tables);
            default:
                return false;
        }
    }

    public string? ExpandColumns(IReadOnlyList<IReadOnlyList<string>> columns)
    {
        if (Action != QuickSqlAction.Columns || columns.Count != Sources.Count || columns.Any(c => c.Count == 0)) return null;
        return string.Join(", ", columns.SelectMany((names, i) => names.Select(Sources[i].Column)));
    }

    public string? ExpandJoin(IReadOnlyList<QuickSqlKey> keys)
    {
        if (Action != QuickSqlAction.JoinCondition || keys.Count == 0) return null;
        var first = keys[0];
        if (first.EarlierSource < 0 || first.EarlierSource >= Sources.Count - 1 ||
            keys.Any(k => k.ConstraintId != first.ConstraintId || k.EarlierSource != first.EarlierSource)) return null;
        var joined = Sources[Sources.Count - 1];
        var earlier = Sources[first.EarlierSource];
        return " ON " + string.Join(" AND ", keys.Select(k =>
            joined.Column(k.JoinedColumn) + " = " + earlier.Column(k.EarlierColumn)));
    }
}
