using System;
using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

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

    // SqlClient can reopen the same DbConnection object with a different login.
    // The provider exposes a new ID when the physical session changes.
    internal static Guid? SessionId(DbConnection active)
        => active.GetType().GetProperty("ClientConnectionId")?.GetValue(active) as Guid?;

    internal static async Task<T> ReadAsync<T>(DbConnection clone, string database,
        Func<DbConnection, CancellationToken, Task<T>> read, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await clone.OpenAsync(token).ConfigureAwait(false);
        if (!string.Equals(clone.Database, database, StringComparison.Ordinal))
            clone.ChangeDatabase(database);
        token.ThrowIfCancellationRequested();
        return await read(clone, token).ConfigureAwait(false);
    }
}
