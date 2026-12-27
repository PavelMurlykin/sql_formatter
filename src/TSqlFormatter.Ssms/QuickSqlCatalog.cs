using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Ssms;

/// <summary>SSMS 20/22 keep the live connection on the SQL document control.
/// Use it only to clone the provider and identify the current catalog. No commands
/// run on the editor session, which can have an open transaction or a running query.</summary>
internal static class QuickSqlCatalog
{
    internal static DbConnection? Active(IVsMonitorSelection selection)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (ErrorHandler.Failed(selection.GetCurrentElementValue(
            (uint)VSConstants.VSSELELEMID.SEID_DocumentFrame, out object current)) ||
            current is not IVsWindowFrame frame ||
            ErrorHandler.Failed(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out object document)) ||
            document?.GetType().Name != "SqlScriptEditorControl") return null;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        if (document.GetType().GetProperty("IsMultipleServerConnection", flags)?.GetValue(document) is true)
            return null;
        for (Type? type = document.GetType(); type != null; type = type.BaseType)
        {
            if (type.Name != "ScriptAndResultsEditorControl") continue;
            var connection = type.GetField("m_connection", flags)?.GetValue(document) as DbConnection;
            return connection?.State == ConnectionState.Open && connection is ICloneable ? connection : null;
        }
        return null;
    }

    private const string Columns = @"
SELECT s.idx, c.name
FROM sources AS s
JOIN sys.columns AS c ON c.object_id = s.id
JOIN sys.objects AS o ON o.object_id = s.id
WHERE o.type IN ('U','V') AND c.is_hidden = 0
ORDER BY s.idx, c.column_id;";

    private const string ForeignKeys = @"
SELECT fk.object_id, previous.idx,
       CASE WHEN lastTable.id = fk.parent_object_id THEN child.name ELSE parentCol.name END,
       CASE WHEN lastTable.id = fk.parent_object_id THEN parentCol.name ELSE child.name END
FROM sources AS lastTable
JOIN sources AS previous ON previous.idx < lastTable.idx AND previous.id <> lastTable.id
JOIN sys.foreign_keys AS fk ON
    (fk.parent_object_id = lastTable.id AND fk.referenced_object_id = previous.id) OR
    (fk.referenced_object_id = lastTable.id AND fk.parent_object_id = previous.id)
JOIN sys.foreign_key_columns AS k ON k.constraint_object_id = fk.object_id
JOIN sys.columns AS child ON child.object_id = k.parent_object_id AND child.column_id = k.parent_column_id
JOIN sys.columns AS parentCol ON parentCol.object_id = k.referenced_object_id AND parentCol.column_id = k.referenced_column_id
WHERE lastTable.idx = (SELECT MAX(idx) FROM sources) AND fk.is_disabled = 0
  AND NOT EXISTS (SELECT 1 FROM sources WHERE id IS NULL)
ORDER BY fk.object_id, previous.idx, k.constraint_column_id;";

    internal static async Task<string?> ExpandAsync(DbConnection connection, string database, QuickSql request,
        CancellationToken token)
    {
        await connection.OpenAsync(token).ConfigureAwait(false);
        if (!string.Equals(connection.Database, database, StringComparison.Ordinal))
            connection.ChangeDatabase(database);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 5;
        var values = new List<string>();
        // Only generated integer ordinals enter the SQL. Object names are parameters.
        for (int i = 0; i < request.Sources.Count; i++)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@t" + i;
            parameter.DbType = DbType.String;
            parameter.Value = request.Sources[i].ObjectName;
            command.Parameters.Add(parameter);
            values.Add($"({i}, OBJECT_ID(@t{i}))");
        }

        bool columns = request.Action == QuickSqlAction.Columns;
        command.CommandText = "WITH sources AS (SELECT idx, id FROM (VALUES " + string.Join(", ", values)
            + ") AS v(idx, id))" + (columns ? Columns : ForeignKeys);
        using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (columns)
        {
            var result = request.Sources.Select(_ => new List<string>()).ToArray();
            while (await reader.ReadAsync(token).ConfigureAwait(false))
                result[reader.GetInt32(0)].Add(reader.GetString(1));
            return request.ExpandColumns(result);
        }

        var keys = new List<QuickSqlKey>();
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            keys.Add(new QuickSqlKey(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3)));
        return request.ExpandJoin(keys);
    }
}
