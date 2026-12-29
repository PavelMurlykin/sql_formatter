using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Snippets;

public enum QuickSqlAction { Snippet, Columns, JoinCondition, Command, GroupBy, Clipboard }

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

    internal QuickSqlSource(string objectName)
    {
        ObjectName = objectName;
        Qualifier = "";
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
public sealed partial class QuickSql
{
    private QuickSql(QuickSqlAction action, SqlTextSpan span, IReadOnlyList<QuickSqlSource> sources, string? body = null, ColumnProjection? projection = null)
    {
        Action = action;
        Span = span;
        Sources = sources;
        SnippetBody = body;
        this.projection = projection;
    }

    private readonly ColumnProjection? projection;

    public QuickSqlAction Action { get; }
    public SqlTextSpan Span { get; }
    public IReadOnlyList<QuickSqlSource> Sources { get; }
    public string? SnippetBody { get; }
    public string? ClipboardKey { get; private set; }

    // Called with only a small window around the caret before copying any editor buffer.
    public static bool IsCandidate(string text, int caret, SnippetShortcuts? shortcuts = null)
    {
        if (caret < 0 || caret > text.Length) return false;
        if (caret < text.Length && text[caret] == '*') return true;
        if (caret == 0 || char.IsWhiteSpace(text[caret - 1])) return false;
        if (text[caret - 1] == '*' ||
            (shortcuts ?? SnippetShortcuts.Default).TryFind(text, caret, out _, out _)) return true;
        return (shortcuts ?? SnippetShortcuts.Default).TryClipboard(text, caret, out _, out _) ||
            CommandCandidate(text, caret) ||
            text.LastIndexOf("join", caret - 1, caret, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static QuickSql? Plan(string sql, int caret, CancellationToken token = default, SnippetShortcuts? shortcuts = null)
    {
        shortcuts ??= SnippetShortcuts.Default;
        if (caret < 0 || caret > sql.Length) return null;
        token.ThrowIfCancellationRequested();
        bool star = (caret < sql.Length && sql[caret] == '*') || (caret > 0 && sql[caret - 1] == '*');
        if (!star)
        {
            if (CommandCandidate(sql, caret) && PlanCommand(sql, caret, token) is { } command) return command;
            if (shortcuts.TryClipboard(sql, caret, out int offset, out var key) && shortcuts.IsCode(sql, offset, caret))
                return new QuickSql(QuickSqlAction.Clipboard, new SqlTextSpan(offset, caret - offset),
                    Array.Empty<QuickSqlSource>()) { ClipboardKey = key };
            if (shortcuts.TryFind(sql, caret, out int start, out string? body) &&
                shortcuts.IsCode(sql, start, caret))
            {
                var shortcutSpan = new SqlTextSpan(start, caret - start);
                if (body == "GROUP BY $columns$" && GroupColumns(sql, start, caret, token) is { } group)
                    return new QuickSql(QuickSqlAction.GroupBy, shortcutSpan, Array.Empty<QuickSqlSource>(), body) { GroupBy = group };
                return new QuickSql(QuickSqlAction.Snippet, shortcutSpan, Array.Empty<QuickSqlSource>(), body);
            }
            if (caret == 0 || char.IsWhiteSpace(sql[caret - 1]) ||
                sql.LastIndexOf("join", caret - 1, caret, StringComparison.OrdinalIgnoreCase) < 0) return null;
        }
        // A missing ON is deliberately invalid SQL. Parse a private copy and require that
        // the synthetic predicate is the actual search condition of a qualified join.
        const string predicate = " ON 1 = 1";
        string input = star ? sql : sql.Insert(caret, predicate);
        var parsed = new ScriptDomSqlParser().Parse(input, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script) return null;
        var nodes = new SqlFragmentWalker().Walk(script, token);
        if (nodes.Any(n => n is UseStatement && n.StartOffset < caret)) return null;

        var tables = new List<TableReference>();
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
            if (query.ForClause != null) return null;
            var projection = ColumnProjection.Create(script, nodes, query, qualifier, token);
            return projection == null ? null : new QuickSql(QuickSqlAction.Columns, span, projection.Sources, projection: projection);
        }
        else
        {
            var join = nodes.OfType<QualifiedJoin>().FirstOrDefault(j =>
                j.SearchCondition.StartOffset == caret + 4 &&
                j.SearchCondition.StartOffset + j.SearchCondition.FragmentLength == caret + predicate.Length);
            if (join?.SecondTableReference is not NamedTableReference right ||
                right.StartOffset + right.FragmentLength != caret || !Collect(join, tables) || tables.Any(t => t is not NamedTableReference)) return null;
            span = new SqlTextSpan(caret, 0);
        }

        // Generating ON still requires real catalog objects on both sides.
        var ctes = new HashSet<string>(nodes.OfType<CommonTableExpression>().Select(c => c.ExpressionName.Value),
            StringComparer.OrdinalIgnoreCase);
        var named = tables.Cast<NamedTableReference>().ToArray();
        if (named.Length == 0 || named.Length > 64 || named.Any(t =>
            t.SchemaObject.Identifiers.Count > 2 || t.SchemaObject.BaseIdentifier.Value.StartsWith("#", StringComparison.Ordinal) ||
            (t.SchemaObject.SchemaIdentifier == null && ctes.Contains(t.SchemaObject.BaseIdentifier.Value)))) return null;
        var sources = named.Select(t => new QuickSqlSource(t)).ToArray();
        if (sources.Select(s => s.Qualifier).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length) return null;
        return new QuickSql(QuickSqlAction.JoinCondition, span, sources);
    }

    private static bool AtStar(SelectStarExpression star, int caret) =>
        caret == star.StartOffset + star.FragmentLength || caret == star.StartOffset + star.FragmentLength - 1;

    internal static bool Collect(TableReference table, List<TableReference> tables)
    {
        switch (table)
        {
            case TableReferenceWithAlias:
                tables.Add(table);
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
        var resolved = ResolveColumns(columns.Select(names => (IReadOnlyList<QuickSqlColumn>)
            names.Select(name => new QuickSqlColumn(name)).ToArray()).ToArray());
        return resolved == null ? null : QuickSqlColumn.Render(resolved);
    }

    public IReadOnlyList<QuickSqlColumn>? ResolveColumns(IReadOnlyList<IReadOnlyList<QuickSqlColumn>> physical)
        => projection?.Resolve(physical);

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
