using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

/// <summary>Identifiers and type IDs are local to this catalog. Collections are read-only snapshots.</summary>
public sealed partial class DatabaseCatalog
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

    internal IReadOnlyList<QuickSqlColumn>? ResolveColumns(QuickSql plan, int[] ids)
    {
        if (ids.Length != plan.Sources.Count || ids.Any(id => !Objects.TryGetValue(id, out var item) || item.Kind is not ("U" or "V"))) return null;
        var primaryKeys = new HashSet<(int, int)>(Indexes.Where(i => i.PrimaryKey).Select(i => (i.ObjectId, i.IndexId)));
        var primaryColumns = new HashSet<(int, int)>(IndexColumns
            .Where(i => primaryKeys.Contains((i.ObjectId, i.IndexId)) && i.KeyOrdinal > 0)
            .Select(i => (i.ObjectId, i.ColumnId)));
        return plan.ResolveColumns(ids.Select(id => (IReadOnlyList<QuickSqlColumn>)byObject[id]
            .Where(c => !c.Hidden).Select(c => new QuickSqlColumn(c.Name, ColumnType(c),
                (primaryColumns.Contains((id, c.Ordinal)) ? "PK  " : "") + (c.Nullable ? "NULL" : "NOT NULL")))
            .ToArray()).ToArray());
    }

    private string ColumnType(CatalogColumn column)
    {
        return TypeText(column.TypeId, column.MaxLength, column.Precision, column.Scale);
    }

    private string TypeText(int id, int length, int precision, int scale)
    {
        if (!Types.TryGetValue(id, out var type)) return "";
        if (type.UserDefined) return type.Name;
        switch (type.Name)
        {
            case "nchar": case "nvarchar": case "binary": case "varbinary": case "char": case "varchar":
                int size = type.Name.StartsWith("n", StringComparison.Ordinal) ? length / 2 : length;
                return type.Name + "(" + (length == -1 ? "max" : size.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ")";
            case "decimal": case "numeric":
                return $"{type.Name}({precision},{scale})";
            case "float" when precision == 24:
                return "float(24)";
            case "time": case "datetime2": case "datetimeoffset":
                return $"{type.Name}({scale})";
            default:
                return type.Name;
        }
    }

    internal string? Expand(QuickSql plan, int[] ids)
    {
        if (plan.Action == QuickSqlAction.Columns)
        {
            var fields = ResolveColumns(plan, ids);
            return fields == null ? null : QuickSqlColumn.Render(fields);
        }
        return SuggestJoins(plan, ids, null, true).Automatic;
    }
}
