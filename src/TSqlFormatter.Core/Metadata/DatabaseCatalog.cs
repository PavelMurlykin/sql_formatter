using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

/// <summary>Identifiers and type IDs are local to this catalog. Collections are read-only snapshots.</summary>
public sealed class DatabaseCatalog
{
    internal DatabaseCatalog(Dictionary<int, string> schemas, Dictionary<int, SqlTypeInfo> types,
        Dictionary<int, CatalogObject> objects, List<CatalogColumn> columns, List<CatalogIndex> indexes,
        List<CatalogIndexColumn> indexColumns, List<CatalogForeignKey> keys, List<CatalogKeyColumn> pairs,
        List<CatalogParameter> parameters)
    {
        Schemas = new System.Collections.ObjectModel.ReadOnlyDictionary<int, string>(schemas);
        Types = new System.Collections.ObjectModel.ReadOnlyDictionary<int, SqlTypeInfo>(types);
        Objects = new System.Collections.ObjectModel.ReadOnlyDictionary<int, CatalogObject>(objects);
        Columns = columns.AsReadOnly();
        Indexes = indexes.AsReadOnly();
        IndexColumns = indexColumns.AsReadOnly();
        ForeignKeys = keys.AsReadOnly();
        ForeignKeyColumns = pairs.AsReadOnly();
        Parameters = parameters.AsReadOnly();
        byObject = columns.ToLookup(c => c.ObjectId);
        byConstraint = pairs.ToLookup(p => p.ConstraintId);
    }

    private readonly ILookup<int, CatalogColumn> byObject;
    private readonly ILookup<int, CatalogKeyColumn> byConstraint;
    public IReadOnlyDictionary<int, string> Schemas { get; }
    public IReadOnlyDictionary<int, SqlTypeInfo> Types { get; }
    public IReadOnlyDictionary<int, CatalogObject> Objects { get; }
    public IReadOnlyList<CatalogColumn> Columns { get; }
    public IReadOnlyList<CatalogIndex> Indexes { get; }
    public IReadOnlyList<CatalogIndexColumn> IndexColumns { get; }
    public IReadOnlyList<CatalogForeignKey> ForeignKeys { get; }
    public IReadOnlyList<CatalogKeyColumn> ForeignKeyColumns { get; }
    public IReadOnlyList<CatalogParameter> Parameters { get; }

    internal string? Expand(QuickSql plan, int[] ids)
    {
        if (ids.Length == 0 || ids.Length != plan.Sources.Count || ids.Any(id => !Objects.ContainsKey(id))) return null;
        if (plan.Action == QuickSqlAction.Columns)
            return plan.ExpandColumns(ids.Select(id => (IReadOnlyList<string>)byObject[id]
                .Where(c => !c.Hidden).Select(c => c.Name).ToArray()).ToArray());

        var matches = new List<QuickSqlKey>();
        int last = ids[ids.Length - 1];
        foreach (var key in ForeignKeys)
        {
            if (key.Disabled || key.ChildId == key.ParentId || (key.ChildId != last && key.ParentId != last)) continue;
            bool child = last == key.ChildId;
            for (int i = 0; i < ids.Length - 1; i++)
            {
                if (ids[i] != (child ? key.ParentId : key.ChildId)) continue;
                foreach (var pair in byConstraint[key.Id])
                    matches.Add(new QuickSqlKey(key.Id, i, child ? pair.Child : pair.Parent, child ? pair.Parent : pair.Child));
            }
        }
        return plan.ExpandJoin(matches);
    }
}
