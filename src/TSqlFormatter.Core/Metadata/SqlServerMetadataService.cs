using System.Data.Common;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Metadata;

/// <summary>One instance per host. The caller owns a dedicated, open connection.
/// Cache entries never retain a provider, connection string, SQL text or module definition.</summary>
public sealed partial class SqlServerMetadataService
{
    private readonly MetadataCache cache = new();
    public int CacheMinutes
    {
        get => cache.Minutes;
        set => cache.Minutes = value;
    }

    public bool Enabled
    {
        get => cache.Enabled;
        set => cache.Enabled = value;
    }

    public Task<DatabaseCatalog> ReadAsync(DbConnection connection, bool refresh, CancellationToken token)
        => ReadAsync(connection, refresh, null, null, token);

    public async Task<string?> ExpandAsync(DbConnection connection, QuickSql request, Action<bool>? onLookup,
        CancellationToken token)
    {
        if (request.GroupBy != null) return request.GroupBy;
        if (request.Action == QuickSqlAction.Command)
            return (await CommandAsync(connection, request, true, false, onLookup, token).ConfigureAwait(false))?.Text;
        return await ResolveAsync<string>(connection, request, onLookup, token, (c, ids) => c.Expand(request, ids))
            .ConfigureAwait(false);
    }

    public async Task<ExpandedSnippet?> CommandAsync(DbConnection connection, QuickSql request, bool comments,
        bool declareInputs, Action<bool>? onLookup, CancellationToken token)
    {
        if (request.Command is not { } kind || request.Sources.Count != 1) return null;
        int generation = cache.Generation;
        int id = 0;
        var catalog = await ReadAsync(connection, false, request.Sources, (ids, hit) =>
        {
            id = ids[0];
            onLookup?.Invoke(hit);
        }, token).ConfigureAwait(false);
        if (!catalog.Objects.TryGetValue(id, out var target) || !DatabaseCatalog.Accepts(target, kind)) return null;
        string? definition = null;
        if (kind is not (SqlCommandKind.Insert or SqlCommandKind.Update))
            definition = await ReadDefinitionAsync(connection, id, token).ConfigureAwait(false);
        var result = catalog.Generate(target, kind, definition, comments, declareInputs, token);
        token.ThrowIfCancellationRequested();
        cache.Check(generation);
        return result;
    }

    public Task<IReadOnlyList<QuickSqlColumn>?> ColumnsAsync(DbConnection connection, QuickSql request, Action<bool>? onLookup,
        CancellationToken token) => ResolveAsync<IReadOnlyList<QuickSqlColumn>>(connection, request, onLookup, token, (c, ids) => c.ResolveColumns(request, ids));

    public Task<JoinSuggestions?> JoinsAsync(DbConnection connection, QuickSql request, string? mappings, bool byName,
        Action<bool>? onLookup, CancellationToken token) => ResolveAsync<JoinSuggestions>(connection, request,
            onLookup, token, (catalog, ids) => catalog.SuggestJoins(request, ids, mappings, byName, token));

    private async Task<T?> ResolveAsync<T>(DbConnection connection, QuickSql request, Action<bool>? onLookup,
        CancellationToken token, Func<DatabaseCatalog, int[], T?> expand) where T : class
    {
        if (request.Action == QuickSqlAction.Snippet) return null;
        var ids = new int[request.Sources.Count];
        var catalog = await ReadAsync(connection, false, request.Sources, (resolved, hit) =>
        {
            ids = resolved;
            onLookup?.Invoke(hit);
        }, token).ConfigureAwait(false);
        return expand(catalog, ids);
    }

    private async Task<DatabaseCatalog> ReadAsync(DbConnection connection, bool refresh, IReadOnlyList<QuickSqlSource>? sources,
        Action<int[], bool>? lookup, CancellationToken token)
    {
        int generation = cache.Generation;
        token.ThrowIfCancellationRequested();
        string[] names = sources?.Select(source => source.ObjectName).ToArray() ?? Array.Empty<string>();
        var context = await SqlServerCatalogReader.ProbeAsync(connection, names, token).ConfigureAwait(false);
        bool IsCurrent(DatabaseCatalog catalog)
        {
            for (int i = 0; i < context.Ids.Length; i++)
            {
                int id = context.Ids[i];
                if (id != 0 && (!catalog.Objects.TryGetValue(id, out var item) || item.Modified != context.Versions[i]))
                    return false;
            }
            return true;
        }

        var result = await cache.GetAsync(context.Scope, generation, refresh, IsCurrent,
            ct => SqlServerCatalogReader.LoadAsync(connection, ct), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        cache.Check(generation);
        // DDL may race the source probe. Do not apply a different version to the editor.
        if (!IsCurrent(result.Value)) throw new InvalidOperationException("Source metadata changed during lookup.");
        lookup?.Invoke(context.Ids, result.Hit);
        return result.Value;
    }

    /// <summary>Always read as the current principal. Hidden or encrypted text is null.</summary>
    public async Task<string?> ReadDefinitionAsync(DbConnection connection, int objectId, CancellationToken token)
    {
        int generation = cache.Generation;
        token.ThrowIfCancellationRequested();
        var definition = await SqlServerCatalogReader.DefinitionAsync(connection, objectId, token).ConfigureAwait(false);
        cache.Check(generation);
        return definition;
    }
}

/// <summary>Serializing fills bounds server work and makes a forced reload a barrier.
/// No lock is held during I/O. Invalidated generations cannot repopulate the cache.</summary>
internal sealed class MetadataCache
{
    private const int Capacity = 4;
    private int minutes = 2;

    internal int Minutes
    {
        get { lock (sync) return minutes; }
        set
        {
            if (value is < 0 or > 60) throw new ArgumentOutOfRangeException(nameof(value));
            lock (sync)
            {
                if (minutes == value) return;
                minutes = value;
                generation++;
                entries.Clear();
            }
        }
    }
    private readonly object sync = new();
    private readonly Dictionary<string, (DateTime Created, DatabaseCatalog Value)> entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim fills = new(1, 1);
    private readonly Func<DateTime> utcNow;
    private int generation;
    private bool enabled = true;

    internal MetadataCache(Func<DateTime>? clock = null) => utcNow = clock ?? (() => DateTime.UtcNow);

    internal bool Enabled
    {
        get { lock (sync) return enabled; }
        set
        {
            lock (sync)
            {
                if (enabled == value) return;
                enabled = value;
                generation++;
                entries.Clear();
            }
        }
    }

    internal int Generation
    {
        get
        {
            lock (sync)
            {
                if (!enabled) throw new OperationCanceledException("Metadata access disabled.");
                return generation;
            }
        }
    }

    internal void Check(int current)
    {
        if (current != Generation) throw new OperationCanceledException("Metadata access changed.");
    }

    internal async Task<(DatabaseCatalog Value, bool Hit)> GetAsync(string scope, int current, bool refresh,
        Func<DatabaseCatalog, bool> valid, Func<CancellationToken, Task<DatabaseCatalog>> read, CancellationToken token)
    {
        await fills.WaitAsync(token).ConfigureAwait(false);
        try
        {
            lock (sync)
            {
                Check(current);
                var now = utcNow();
                foreach (var old in entries.Where(e => now < e.Value.Created || now - e.Value.Created >= TimeSpan.FromMinutes(minutes)).ToArray())
                    entries.Remove(old.Key);
                if (!refresh && entries.TryGetValue(scope, out var item) && valid(item.Value))
                    return (item.Value, true);
                entries.Remove(scope);
            }

            var snapshot = await read(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock (sync)
            {
                Check(current);
                if (entries.Count >= Capacity)
                    entries.Remove(entries.OrderBy(x => x.Value.Created).First().Key);
                if (minutes > 0) entries[scope] = (utcNow(), snapshot);
                return (snapshot, false);
            }
        }
        finally { fills.Release(); }
    }
}
