using System.Data;
using System.Data.Common;
using System.Text;

namespace TSqlFormatter.Core.Metadata;

/// <summary>Reads provider metadata from a dedicated, already open connection. Never executes editor text.</summary>
internal static class SqlServerCatalogReader
{
    // Do not fetch SQL module bodies while expanding a star or JOIN. They are read on demand.
    private const string CatalogSql = @"
SELECT schema_id, name FROM sys.schemas;
SELECT user_type_id, schema_id, name, system_type_id, max_length, precision, scale, is_user_defined, is_table_type
FROM sys.types;
SELECT o.object_id, o.schema_id, o.name, o.type, o.modify_date,
       CAST(CASE WHEN m.object_id IS NULL THEN 0 ELSE 1 END AS bit)
FROM sys.objects AS o
LEFT JOIN sys.sql_modules AS m ON m.object_id = o.object_id
WHERE o.type IN ('U','V','P','PC','FN','IF','TF','FS','FT','TR','AF','TT');
SELECT c.object_id, c.column_id, c.name, c.user_type_id, c.max_length, c.precision, c.scale,
       c.is_nullable, c.is_identity, c.is_computed, c.is_hidden, c.collation_name,
       CAST(CASE WHEN c.generated_always_type <> 0 OR c.is_column_set = 1 THEN 1 ELSE 0 END AS bit),
       CAST(CASE WHEN c.default_object_id <> 0 THEN 1 ELSE 0 END AS bit)
FROM sys.columns AS c
JOIN sys.objects AS obj ON obj.object_id = c.object_id
WHERE obj.type IN ('U','V','P','PC','FN','IF','TF','FS','FT','TR','AF','TT')
ORDER BY c.object_id, c.column_id;
SELECT i.object_id, i.index_id, i.name, i.is_primary_key, i.is_unique, i.is_disabled, i.type_desc
FROM sys.indexes AS i
JOIN sys.objects AS obj ON obj.object_id = i.object_id AND obj.type IN ('U','V','TT')
WHERE i.index_id > 0 AND i.is_hypothetical = 0 AND i.name IS NOT NULL;
SELECT ic.object_id, ic.index_id, ic.column_id, ic.index_column_id, ic.key_ordinal,
       ic.is_included_column, ic.is_descending_key
FROM sys.index_columns AS ic
JOIN sys.objects AS obj ON obj.object_id = ic.object_id AND obj.type IN ('U','V','TT')
JOIN sys.indexes AS i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
WHERE i.index_id > 0 AND i.is_hypothetical = 0 AND i.name IS NOT NULL
ORDER BY ic.object_id, ic.index_id, ic.index_column_id;
SELECT object_id, name, parent_object_id, referenced_object_id, is_disabled, is_not_trusted
FROM sys.foreign_keys;
SELECT k.constraint_object_id, k.constraint_column_id, a.name, b.name
FROM sys.foreign_key_columns AS k
JOIN sys.columns AS a ON a.object_id = k.parent_object_id AND a.column_id = k.parent_column_id
JOIN sys.columns AS b ON b.object_id = k.referenced_object_id AND b.column_id = k.referenced_column_id
ORDER BY k.constraint_object_id, k.constraint_column_id;
SELECT object_id, parameter_id, name, user_type_id, max_length, precision, scale, is_output, is_readonly
FROM sys.parameters ORDER BY object_id, parameter_id;";

    private const string ProbeSql = @"
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')), DB_NAME(), DB_ID(),
       ORIGINAL_LOGIN(), SUSER_SNAME(), CONVERT(varchar(172), SUSER_SID(), 2),
       USER_NAME(), USER_ID(), SCHEMA_NAME();
SELECT principal_id, CONVERT(varchar(172), sid, 2), usage FROM sys.user_token
ORDER BY principal_id, sid, usage;";

    internal static async Task<(string Scope, int[] Ids, DateTime[] Versions)> ProbeAsync(
        DbConnection connection, IReadOnlyList<string> names, CancellationToken token)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 5;
        var query = new StringBuilder(ProbeSql);
        if (names.Count > 0)
        {
            query.Append("SELECT x.n, o.object_id, o.modify_date FROM (VALUES ");
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0) query.Append(',');
                var p = command.CreateParameter();
                p.ParameterName = "@name" + i;
                p.DbType = DbType.String;
                p.Value = names[i];
                command.Parameters.Add(p);
                query.Append('(').Append(i).Append(", OBJECT_ID(").Append(p.ParameterName).Append("))");
            }
            // Resolve one-part names and case sensitivity on the target server, even on a hit.
            query.Append(@") AS x(n, id) LEFT JOIN
                sys.objects AS o ON o.object_id = x.id AND o.type IN ('U','V','P','FN','IF','TF','TR');");
        }

        command.CommandText = query.ToString();
        using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false)) throw new InvalidOperationException("No catalog context.");
        // Length prefixes avoid collisions even with separators in logins or object names.
        var scope = new StringBuilder();
        void Append(string? part) => scope.Append(part?.Length ?? -1).Append(':').Append(part);
        Append(connection.DataSource);
        Append(connection.GetType().FullName);
        for (int i = 0; i < reader.FieldCount; i++) Append(reader.GetValue(i).ToString());
        if (!await reader.NextResultAsync(token).ConfigureAwait(false)) throw new InvalidOperationException("No user token.");
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            for (int i = 0; i < reader.FieldCount; i++) Append(reader.GetValue(i).ToString());

        var ids = new int[names.Count];
        var versions = new DateTime[names.Count];
        if (names.Count > 0)
        {
            if (!await reader.NextResultAsync(token).ConfigureAwait(false)) throw new InvalidOperationException("No sources.");
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                if (reader.IsDBNull(1)) continue;
                int index = reader.GetInt32(0);
                ids[index] = reader.GetInt32(1);
                versions[index] = reader.GetDateTime(2);
            }
        }
        return (scope.ToString(), ids, versions);
    }

    internal static async Task<string?> DefinitionAsync(DbConnection connection, int objectId, CancellationToken token)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 5;
        command.CommandText = "SELECT definition FROM sys.sql_modules WHERE object_id = @id;";
        var id = command.CreateParameter();
        id.ParameterName = "@id";
        id.DbType = DbType.Int32;
        id.Value = objectId;
        command.Parameters.Add(id);
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) as string;
    }

    internal static async Task<DatabaseCatalog> LoadAsync(DbConnection connection, CancellationToken token)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 12;
        command.CommandText = CatalogSql;
        using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        int budget = 250000;
        async Task Read(Action add, bool next = true)
        {
            if (next && !await reader.NextResultAsync(token).ConfigureAwait(false))
                throw new DataException("Incomplete metadata batch.");
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                if (--budget < 0) throw new DataException("Metadata row limit exceeded.");
                add();
            }
        }

        int Int(int i) => Convert.ToInt32(reader.GetValue(i));
        string Str(int i) => reader.GetString(i);
        bool Bit(int i) => reader.GetBoolean(i);
        var schemas = new Dictionary<int, string>();
        var types = new Dictionary<int, SqlTypeInfo>();
        var objects = new Dictionary<int, CatalogObject>();
        var columns = new List<CatalogColumn>();
        var indexes = new List<CatalogIndex>();
        var members = new List<CatalogIndexColumn>();
        var keys = new List<CatalogForeignKey>();
        var pairs = new List<CatalogKeyColumn>();
        var parameters = new List<CatalogParameter>();
        await Read(() => schemas.Add(Int(0), Str(1)), next: false).ConfigureAwait(false);
        await Read(() => types.Add(Int(0), new SqlTypeInfo(Int(0), Int(1), Str(2), Int(3), Int(4), Int(5), Int(6),
            Bit(7), Bit(8)))).ConfigureAwait(false);
        await Read(() => objects.Add(Int(0), new CatalogObject(Int(0), Int(1), Str(2), Str(3).TrimEnd(),
            reader.GetDateTime(4), Bit(5)))).ConfigureAwait(false);
        await Read(() => columns.Add(new CatalogColumn(Int(0), Int(1), Str(2), Int(3), Int(4), Int(5), Int(6),
            Bit(7), Bit(8), Bit(9), Bit(10), reader.IsDBNull(11) ? null : Str(11), Bit(12), Bit(13)))).ConfigureAwait(false);
        await Read(() => indexes.Add(new CatalogIndex(Int(0), Int(1), Str(2), Bit(3), Bit(4), Bit(5), Str(6)))).ConfigureAwait(false);
        await Read(() => members.Add(new CatalogIndexColumn(Int(0), Int(1), Int(2), Int(3), Int(4), Bit(5), Bit(6)))).ConfigureAwait(false);
        await Read(() => keys.Add(new CatalogForeignKey(Int(0), Str(1), Int(2), Int(3), Bit(4), Bit(5)))).ConfigureAwait(false);
        await Read(() => pairs.Add(new CatalogKeyColumn(Int(0), Int(1), Str(2), Str(3)))).ConfigureAwait(false);
        await Read(() => parameters.Add(new CatalogParameter(Int(0), Int(1), Str(2), Int(3), Int(4), Int(5),
            Int(6), Bit(7), Bit(8)))).ConfigureAwait(false);
        return new DatabaseCatalog(schemas, types, objects, columns, indexes, members, keys, pairs, parameters);
    }
}
