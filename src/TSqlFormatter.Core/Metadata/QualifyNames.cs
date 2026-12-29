using System.Data.Common;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

public sealed partial class SqlServerMetadataService
{
    /// <summary>Bind the objects of one statement using server-side name resolution. The editor text stays local.</summary>
    public async Task<string?> QualifyAsync(DbConnection connection, string sql, CancellationToken token)
    {
        var parser = new ScriptDomSqlParser();
        var parsed = parser.Parse(sql, SqlDialectVersion.Auto, token);
        if (!parsed.ParseSucceeded || parsed.Root is not TSqlScript script || script.Batches.Count != 1 ||
            script.Batches[0].Statements.Count != 1) return null;
        var statement = script.Batches[0].Statements[0];
        if (statement is not (SelectStatement or InsertStatement or UpdateStatement or DeleteStatement)) return null;

        var nodes = new SqlFragmentWalker().Walk(statement, token);
        // Keep one binding scope. CTEs, derived sources and correlated names need their own namespaces.
        if (nodes.Any(n => n is CommonTableExpression or QueryDerivedTable or InlineDerivedTable or
            VariableTableReference or SchemaObjectFunctionTableReference or ScalarSubquery or BinaryQueryExpression) ||
            nodes.OfType<QuerySpecification>().Count() > 1 ||
            nodes.OfType<UpdateSpecification>().Any(u => u.FromClause != null) ||
            nodes.OfType<DeleteSpecification>().Any(d => d.FromClause != null)) return null;
        var tables = nodes.OfType<NamedTableReference>().ToArray();
        if (tables.Length is 0 or > 64 || tables.Any(t => t.SchemaObject.Identifiers.Count > 2 ||
            t.SchemaObject.BaseIdentifier.Value.StartsWith("#", StringComparison.Ordinal))) return null;
        var sources = tables.Select(t => new QuickSqlSource(t)).ToArray();
        if (sources.Select(t => t.Qualifier).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length) return null;
        int[] ids = Array.Empty<int>();
        var catalog = await ReadAsync(connection, false, sources, (resolved, _) => ids = resolved, token).ConfigureAwait(false);
        var edits = new SortedDictionary<int, string>();
        var columns = new List<HashSet<string>>();
        for (int i = 0; i < ids.Length; i++)
        {
            if (!catalog.Objects.TryGetValue(ids[i], out var obj) || obj.Kind is not ("U" or "V") ||
                !catalog.Schemas.TryGetValue(obj.SchemaId, out var schema)) return null;
            var name = tables[i].SchemaObject;
            if (name.SchemaIdentifier == null)
                edits.Add(name.StartOffset, SqlIdentifierText.Format(schema) + ".");
            columns.Add(new HashSet<string>(catalog.Columns.Where(c => c.ObjectId == obj.Id && !c.Hidden)
                .Select(c => c.Name), StringComparer.OrdinalIgnoreCase));
        }

        // INSERT targets and UPDATE SET left sides are not SELECT sources. Never rewrite an output alias.
        if (statement is SelectStatement select && select.Into == null)
        {
            var order = select.QueryExpression.OrderByClause;
            foreach (var column in nodes.OfType<ColumnReferenceExpression>())
            {
                token.ThrowIfCancellationRequested();
                if (column.MultiPartIdentifier?.Identifiers.Count != 1 || column.ColumnType != ColumnType.Regular ||
                    order != null && column.StartOffset >= order.StartOffset) continue;
                string name = column.MultiPartIdentifier.Identifiers[0].Value;
                int owner = columns.FindIndex(fields => fields.Contains(name));
                if (owner < 0 || columns.FindLastIndex(fields => fields.Contains(name)) != owner) continue;
                edits[column.StartOffset] = SqlIdentifierText.Format(sources[owner].Qualifier) + ".";
            }
        }
        if (edits.Count == 0) return null;
        var result = new System.Text.StringBuilder(sql);
        foreach (var edit in edits.Reverse()) result.Insert(edit.Key, edit.Value);
        string text = result.ToString();
        return parser.Parse(text, SqlDialectVersion.Auto, token).ParseSucceeded ? text : null;
    }
}
