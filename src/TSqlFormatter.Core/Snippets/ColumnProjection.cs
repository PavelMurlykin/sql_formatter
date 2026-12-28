using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace TSqlFormatter.Core.Snippets;

/// <summary>Bind only the SELECT containing the requested star. Only physical stars
/// become catalog probes. Projected names always belong to the outermost alias.</summary>
internal sealed class ColumnProjection
{
    private readonly Dictionary<string, CommonTableExpression> ctes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TableDefinition?> locals = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<CommonTableExpression> visiting = new();
    private readonly Dictionary<CommonTableExpression, List<Part>> resolved = new();
    private readonly List<QuickSqlSource> sources = new();
    private readonly List<(string Alias, List<Part> Parts)> groups = new();
    private readonly CancellationToken token;
    private int remaining = 4096;
    private int depth;

    private sealed class Part
    {
        internal Part(QuickSqlColumn column) => Column = column;
        internal Part(int source) => Source = source;
        internal QuickSqlColumn? Column { get; }
        internal int Source { get; }
    }

    private ColumnProjection(CancellationToken token) => this.token = token;
    internal IReadOnlyList<QuickSqlSource> Sources => sources;

    internal static ColumnProjection? Create(TSqlScript script, IReadOnlyList<TSqlFragment> nodes,
        QuerySpecification query, string? qualifier, CancellationToken token)
    {
        var scope = new ColumnProjection(token);
        var statement = nodes.OfType<StatementWithCtesAndXmlNamespaces>()
            .Where(s => s.StartOffset <= query.StartOffset && s.StartOffset + s.FragmentLength >= query.StartOffset + query.FragmentLength)
            .OrderBy(s => s.FragmentLength).FirstOrDefault();
        if (statement?.WithCtesAndXmlNamespaces is { } clause)
            foreach (var cte in clause.CommonTableExpressions)
            {
                if (scope.ctes.ContainsKey(cte.ExpressionName.Value)) return null;
                scope.ctes.Add(cte.ExpressionName.Value, cte);
            }

        // Local declarations are intentionally batch-local. An intervening DDL statement
        // invalidates a temporary table shape. Never look up session objects on a clone.
        var batch = script.Batches.First(b => b.Statements.Any(s =>
            s.StartOffset <= query.StartOffset && s.StartOffset + s.FragmentLength > query.StartOffset));
        foreach (var s in batch.Statements.TakeWhile(s => s.StartOffset < (statement?.StartOffset ?? query.StartOffset)))
        {
            if (s is CreateTableStatement create && create.SchemaObjectName.BaseIdentifier.Value.StartsWith("#", StringComparison.Ordinal))
                scope.AddLocal(create.SchemaObjectName.BaseIdentifier.Value, create.Definition);
            if (s is DeclareTableVariableStatement variable)
                scope.AddLocal(variable.Body.VariableName.Value, variable.Body.Definition);
            if (s is AlterTableStatement alter) scope.locals[alter.SchemaObjectName.BaseIdentifier.Value] = null;
            if (s is DropTableStatement drop)
                foreach (var obj in drop.Objects) scope.locals.Remove(obj.BaseIdentifier.Value);
            if (s is IfStatement or WhileStatement or BeginEndBlockStatement or TryCatchStatement or ExecuteStatement)
                scope.locals.Clear();
        }
        if (!ForEachSource(query, qualifier, (alias, table) =>
        {
            var fields = scope.Source(table);
            if (fields == null || fields.Count == 0) return false;
            scope.groups.Add((alias, fields));
            return true;
        })) return null;
        if (scope.sources.Count == 0 && scope.Resolve(Array.Empty<QuickSqlColumn[]>()) == null) return null;
        return scope;
    }

    private void AddLocal(string name, TableDefinition definition)
        => locals[name] = locals.ContainsKey(name) ? null : definition;

    private static bool ForEachSource(QuerySpecification query, string? qualifier, Func<string, TableReference, bool> add)
    {
        if (query.FromClause == null) return false;
        var tables = new List<TableReference>();
        foreach (var table in query.FromClause.TableReferences)
            if (!QuickSql.Collect(table, tables)) return false;
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool found = false;
        foreach (var table in tables)
        {
            var name = (table as TableReferenceWithAlias)?.Alias ?? (table as NamedTableReference)?.SchemaObject.BaseIdentifier;
            if (name == null || !aliases.Add(name.Value)) return false;
            if (qualifier != null && !string.Equals(name.Value, qualifier, StringComparison.OrdinalIgnoreCase)) continue;
            if (!add(name.Value, table)) return false;
            found = true;
        }
        return found;
    }

    private List<Part>? Source(TableReference table)
    {
        token.ThrowIfCancellationRequested();
        if (--remaining < 0 || depth >= 64) return null;
        switch (table)
        {
            case QueryDerivedTable derived:
                return Project(derived.QueryExpression, derived.Columns);
            case InlineDerivedTable values when values.Columns.Count > 0 &&
                values.RowValues.All(r => r.ColumnValues.Count == values.Columns.Count):
                return Named(values.Columns);
            case VariableTableReference variable:
                return Local(variable.Variable.Name);
            case NamedTableReference named when named.SchemaObject.Identifiers.Count <= 2:
                var name = named.SchemaObject.BaseIdentifier.Value;
                if (name.StartsWith("#", StringComparison.Ordinal)) return Local(name);
                if (named.SchemaObject.SchemaIdentifier == null && ctes.TryGetValue(name, out var cte))
                {
                    if (resolved.TryGetValue(cte, out var cached)) return cached;
                    if (!visiting.Add(cte)) return null;
                    var columns = Project(cte.QueryExpression, cte.Columns);
                    visiting.Remove(cte);
                    if (columns != null) resolved.Add(cte, columns);
                    return columns;
                }
                if (sources.Count >= 64) return null;
                sources.Add(new QuickSqlSource(named));
                return new List<Part> { new Part(sources.Count - 1) };
            default:
                return null;
        }
    }

    private List<Part>? Local(string name)
    {
        if (!locals.TryGetValue(name, out var definition) || definition == null) return null;
        return definition.ColumnDefinitions.Select(c => new Part(new QuickSqlColumn(c.ColumnIdentifier.Value))).ToList();
    }

    private static List<Part> Named(IList<Identifier> names) =>
        names.Select(n => new Part(new QuickSqlColumn(n.Value))).ToList();

    private List<Part>? Project(QueryExpression expression, IList<Identifier> names)
    {
        // Set operations expose names from the first branch. Explicit lists also
        // name expressions (and recursive CTE columns) without visiting the body.
        while (true)
        {
            if (expression is QueryParenthesisExpression parens) expression = parens.QueryExpression;
            else if (expression is BinaryQueryExpression binary) expression = binary.FirstQueryExpression;
            else break;
        }
        if (expression is not QuerySpecification query || expression.ForClause != null) return null;
        if (names.Count > 0)
            return query.SelectElements.Any(x => x is SelectStarExpression) || names.Count == query.SelectElements.Count
                ? Named(names) : null;

        var result = new List<Part>();
        depth++;
        foreach (var item in query.SelectElements)
        {
            if (--remaining < 0) return null;
            if (item is SelectScalarExpression scalar)
            {
                var name = scalar.ColumnName?.Value;
                if (name == null && scalar.Expression is ColumnReferenceExpression column)
                    name = column.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value;
                if (string.IsNullOrEmpty(name)) return null;
                result.Add(new Part(new QuickSqlColumn(name!)));
            }
            else if (item is SelectStarExpression star && star.Qualifier?.Identifiers.Count is not > 1)
            {
                if (!ForEachSource(query, star.Qualifier?.Identifiers[0].Value, (_, table) =>
                {
                    var fields = Source(table);
                    if (fields == null || fields.Count > 4096 - result.Count) return false;
                    result.AddRange(fields);
                    return true;
                })) return null;
            }
            else return null;
        }
        depth--;
        return result;
    }

    internal IReadOnlyList<QuickSqlColumn>? Resolve(IReadOnlyList<IReadOnlyList<QuickSqlColumn>> physical)
    {
        if (physical.Count != sources.Count || physical.Any(c => c.Count == 0)) return null;
        var columns = new List<QuickSqlColumn>();
        foreach (var group in groups)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in group.Parts)
            {
                var fields = part.Column == null ? physical[part.Source] : new[] { part.Column };
                foreach (var field in fields)
                {
                    if (columns.Count >= 4096 || !seen.Add(field.Name) || field.Name.Length is 0 or > 128) return null;
                    columns.Add(field.Qualify(group.Alias));
                }
            }
        }
        return columns.Count == 0 ? null : columns;
    }
}
