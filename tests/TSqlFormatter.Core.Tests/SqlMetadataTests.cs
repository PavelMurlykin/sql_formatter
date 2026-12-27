using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class SqlMetadataTests
{
    private static DatabaseCatalog Snapshot() => new(new(), new(), new(), new(), new(), new(), new(), new(), new());

    [Fact]
    public async Task Reuses_only_valid_entries_in_the_same_scope_until_expiry()
    {
        var clock = DateTime.UtcNow;
        var cache = new MetadataCache(() => clock);
        Task<(DatabaseCatalog Value, bool Hit)> Get(string key, bool refresh = false, bool valid = true) =>
            cache.GetAsync(key, cache.Generation, refresh, _ => valid, _ => Task.FromResult(Snapshot()), CancellationToken.None);

        var first = await Get("a");
        Assert.False(first.Hit);
        Assert.Same(first.Value, (await Get("a")).Value);
        Assert.NotSame(first.Value, (await Get("b")).Value);
        var forced = await Get("a", refresh: true);
        Assert.False(forced.Hit);
        Assert.NotSame(first.Value, forced.Value);
        Assert.True((await Get("a")).Hit);
        Assert.False((await Get("a", valid: false)).Hit);
        clock = clock.AddMinutes(2);
        Assert.False((await Get("a")).Hit);
        clock = clock.AddMinutes(-3);
        Assert.False((await Get("a")).Hit);
        foreach (var key in new[] { "b", "c", "d", "e" })
        {
            clock = clock.AddSeconds(1);
            Assert.False((await Get(key)).Hit);
        }
        Assert.False((await Get("a")).Hit);
    }

    [Fact]
    public async Task Parallel_requests_share_a_single_successful_fill()
    {
        var cache = new MetadataCache();
        var loading = new TaskCompletionSource<DatabaseCatalog>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var tasks = Enumerable.Range(0, 10).Select(_ => cache.GetAsync("scope", cache.Generation, false,
            _ => true, _ => { Interlocked.Increment(ref calls); return loading.Task; }, CancellationToken.None)).ToArray();
        loading.SetResult(Snapshot());
        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, calls);
        Assert.Single(results, x => !x.Hit);
        Assert.All(results, x => Assert.Same(results[0].Value, x.Value));
    }

    [Fact]
    public async Task Disable_rejects_pending_and_future_reads_without_touching_connection()
    {
        var service = new SqlServerMetadataService { Enabled = false };
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ReadAsync(null!, false, default));
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ReadDefinitionAsync(null!, 1, default));
        var cache = new MetadataCache();
        var work = new TaskCompletionSource<DatabaseCatalog>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = cache.GetAsync("a", cache.Generation, false, _ => true, _ => work.Task, default);
        cache.Enabled = false;
        cache.Enabled = true;
        work.SetResult(Snapshot());
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        Assert.False((await cache.GetAsync("a", cache.Generation, false, _ => true,
            _ => Task.FromResult(Snapshot()), default)).Hit);
    }

    [Fact]
    public async Task Failed_refresh_does_not_restore_stale_data_or_cache_a_fault()
    {
        var cache = new MetadataCache();
        Task<(DatabaseCatalog Value, bool Hit)> Read() => cache.GetAsync("a", cache.Generation,
            false, _ => true, _ => Task.FromResult(Snapshot()), default);
        await Read();
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync("a", cache.Generation,
            true, _ => true, _ => throw new InvalidOperationException(), default));
        Assert.False((await Read()).Hit);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetAsync("a", cache.Generation,
            false, _ => true, _ => Task.FromResult(Snapshot()), new CancellationToken(true)));
    }

    [Fact]
    public void Expansions_skip_hidden_columns_and_disabled_constraints_and_keep_composite_order()
    {
        var date = DateTime.UtcNow;
        var db = new DatabaseCatalog(new(), new(), new()
        {
            [1] = new CatalogObject(1, 1, "Customers", "U", date, false),
            [2] = new CatalogObject(2, 1, "Orders", "U", date, false)
        }, new()
        {
            new CatalogColumn(1, 1, "Id", 1, 4, 10, 0, false, false, false, false),
            new CatalogColumn(1, 2, "Private", 1, 4, 10, 0, false, false, false, true),
            new CatalogColumn(1, 3, "Order", 1, 4, 10, 0, false, false, false, false)
        }, new(), new(), new()
        {
            new CatalogForeignKey(3, "FK1", 2, 1, false, false),
            new CatalogForeignKey(4, "FK2", 2, 1, true, false)
        }, new()
        {
            new CatalogKeyColumn(3, 1, "OwnerId", "Id"),
            new CatalogKeyColumn(3, 2, "RegionId", "SiteId"),
            new CatalogKeyColumn(4, 1, "OtherId", "Id")
        }, new());

        const string query = "SELECT * FROM Customers AS c";
        var star = QuickSql.Plan(query, query.IndexOf('*'))!;
        Assert.Equal("c.Id, c.[Order]", db.Expand(star, new[] { 1 }));
        Assert.Null(db.Expand(star, new[] { 0 }));
        const string join = "SELECT * FROM Customers c INNER JOIN Orders o";
        var plan = QuickSql.Plan(join, join.Length)!;
        Assert.Equal(" ON o.OwnerId = c.Id AND o.RegionId = c.SiteId", db.Expand(plan, new[] { 1, 2 }));
        Assert.Equal(" ON o.Id = c.OwnerId AND o.SiteId = c.RegionId", db.Expand(plan, new[] { 2, 1 }));
        Assert.Null(db.Expand(plan, new[] { 0, 1 }));
    }
}
