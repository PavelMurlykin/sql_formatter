namespace TSqlFormatter.Core.Metadata;

public sealed class SqlTypeInfo
{
    internal SqlTypeInfo(int id, int schemaId, string name, int systemTypeId, int maxLength, int precision, int scale, bool userDefined, bool tableType)
    {
        Id = id;
        SchemaId = schemaId;
        Name = name;
        SystemTypeId = systemTypeId;
        MaxLength = maxLength;
        Precision = precision;
        Scale = scale;
        UserDefined = userDefined;
        TableType = tableType;
    }

    public int Id { get; }
    public int SchemaId { get; }
    public string Name { get; }
    public int SystemTypeId { get; }
    public int MaxLength { get; }
    public int Precision { get; }
    public int Scale { get; }
    public bool UserDefined { get; }
    public bool TableType { get; }
}

public sealed class CatalogObject
{
    internal CatalogObject(int id, int schemaId, string name, string kind, DateTime modified, bool hasSqlModule)
    {
        Id = id;
        SchemaId = schemaId;
        Name = name;
        Kind = kind;
        Modified = modified;
        HasSqlModule = hasSqlModule;
    }

    public int Id { get; }
    public int SchemaId { get; }
    public string Name { get; }
    public string Kind { get; }
    public DateTime Modified { get; }
    public bool HasSqlModule { get; }
}

public sealed class CatalogColumn
{
    internal CatalogColumn(int objectId, int ordinal, string name, int typeId, int maxLength, int precision, int scale, bool nullable, bool identity, bool computed, bool hidden, string? collation = null,
        bool generated = false, bool hasDefault = false)
    {
        ObjectId = objectId;
        Ordinal = ordinal;
        Name = name;
        TypeId = typeId;
        MaxLength = maxLength;
        Precision = precision;
        Scale = scale;
        Nullable = nullable;
        Identity = identity;
        Computed = computed;
        Hidden = hidden;
        Collation = collation;
        Generated = generated;
        HasDefault = hasDefault;
    }

    public int ObjectId { get; }
    public int Ordinal { get; }
    public string Name { get; }
    public int TypeId { get; }
    public int MaxLength { get; }
    public int Precision { get; }
    public int Scale { get; }
    public bool Nullable { get; }
    public bool Identity { get; }
    public bool Computed { get; }
    public bool Hidden { get; }
    public string? Collation { get; }
    public bool Generated { get; }
    public bool HasDefault { get; }
}

public sealed class CatalogIndex
{
    internal CatalogIndex(int objectId, int indexId, string name, bool primaryKey, bool unique, bool disabled, string kind)
    {
        ObjectId = objectId;
        IndexId = indexId;
        Name = name;
        PrimaryKey = primaryKey;
        Unique = unique;
        Disabled = disabled;
        Kind = kind;
    }

    public int ObjectId { get; }
    public int IndexId { get; }
    public string Name { get; }
    public bool PrimaryKey { get; }
    public bool Unique { get; }
    public bool Disabled { get; }
    public string Kind { get; }
}

public sealed class CatalogIndexColumn
{
    internal CatalogIndexColumn(int objectId, int indexId, int columnId, int ordinal, int keyOrdinal, bool included, bool descending)
    {
        ObjectId = objectId;
        IndexId = indexId;
        ColumnId = columnId;
        Ordinal = ordinal;
        KeyOrdinal = keyOrdinal;
        Included = included;
        Descending = descending;
    }

    public int ObjectId { get; }
    public int IndexId { get; }
    public int ColumnId { get; }
    public int Ordinal { get; }
    public int KeyOrdinal { get; }
    public bool Included { get; }
    public bool Descending { get; }
}

public sealed class CatalogForeignKey
{
    internal CatalogForeignKey(int id, string name, int childId, int parentId, bool disabled, bool untrusted)
    {
        Id = id;
        Name = name;
        ChildId = childId;
        ParentId = parentId;
        Disabled = disabled;
        Untrusted = untrusted;
    }

    public int Id { get; }
    public string Name { get; }
    public int ChildId { get; }
    public int ParentId { get; }
    public bool Disabled { get; }
    public bool Untrusted { get; }
}

public sealed class CatalogKeyColumn
{
    internal CatalogKeyColumn(int constraintId, int ordinal, string child, string parent)
    {
        ConstraintId = constraintId;
        Ordinal = ordinal;
        Child = child;
        Parent = parent;
    }

    public int ConstraintId { get; }
    public int Ordinal { get; }
    public string Child { get; }
    public string Parent { get; }
}

public sealed class CatalogParameter
{
    internal CatalogParameter(int objectId, int ordinal, string name, int typeId, int maxLength, int precision, int scale, bool output, bool readOnly)
    {
        ObjectId = objectId;
        Ordinal = ordinal;
        Name = name;
        TypeId = typeId;
        MaxLength = maxLength;
        Precision = precision;
        Scale = scale;
        Output = output;
        ReadOnly = readOnly;
    }

    public int ObjectId { get; }
    public int Ordinal { get; }
    public string Name { get; }
    public int TypeId { get; }
    public int MaxLength { get; }
    public int Precision { get; }
    public int Scale { get; }
    public bool Output { get; }
    public bool ReadOnly { get; }
}
