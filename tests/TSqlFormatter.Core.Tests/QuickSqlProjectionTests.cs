using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public class QuickSqlProjectionTests
{
    private static QuickSql? Plan(string sql) => QuickSql.Plan(sql.Replace("|", ""), sql.IndexOf('|'));

    [Theory]
    [InlineData("WITH q AS (SELECT 1 AS n) SELECT *| FROM q", "q.n")]
    [InlineData("SELECT *| FROM (SELECT 1 AS x) AS sub", "sub.x")]
    [InlineData("WITH a AS (SELECT t.Id, 'x' AS [two words], n = 1 FROM dbo.T t), b AS (SELECT a.*, 2 AS [Order] FROM a) SELECT B.*| FROM b AS B", "B.Id, B.[two words], B.n, B.[Order]")]
    [InlineData("WITH q ([a b], [c]]d]) AS (SELECT 1, 2) SELECT |* FROM q AS [x y]", "[x y].[a b], [x y].[c]]d]")]
    [InlineData("WITH q(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM q WHERE n<3) SELECT *| FROM q", "q.n")]
    [InlineData("SELECT *| FROM (SELECT 1, 2) AS d(x, y)", "d.x, d.y")]
    [InlineData("SELECT *| FROM (VALUES (1, 2), (3, 4)) AS a(x,y)", "a.x, a.y")]
    [InlineData("SELECT *| FROM (SELECT 1 AS n UNION ALL SELECT 2 AS m) v", "v.n")]
    [InlineData("SELECT d.*| FROM dbo.Parent p CROSS APPLY (SELECT p.Id, 1 + 1 AS [Rank number]) d", "d.Id, d.[Rank number]")]
    [InlineData("WITH x AS (SELECT 1 a) SELECT * FROM (SELECT x.*| FROM x) d", "x.a")]
    [InlineData("WITH x AS (SELECT 1 a) SELECT * FROM x; WITH x AS (SELECT 2 b) SELECT *| FROM x", "x.b")]
    [InlineData("WITH q AS (SELECT 1 n) SELECT *| FROM q CROSS JOIN (SELECT 2 n) d", "q.n, d.n")]
    [InlineData("SELECT *| FROM (SELECT (SELECT 1) AS [a], [b] = 2) s", "s.a, s.b")]
    [InlineData("CREATE TABLE #t(id int, [a b] AS id + 1); SELECT *| FROM #t s", "s.id, s.[a b]")]
    [InlineData("DECLARE @x TABLE (Id int, Label varchar(30)); SELECT *| FROM @x v", "v.Id, v.Label")]
    [InlineData("CREATE TABLE #t(n int); WITH q AS (SELECT * FROM #t) SELECT *| FROM q", "q.n")]
    public void Local_outputs_use_the_nearest_alias_and_do_not_need_a_connection(string sql, string expected)
    {
        var request = Assert.IsType<QuickSql>(Plan(sql));
        Assert.Empty(request.Sources);
        Assert.Equal(expected, request.ExpandColumns(Array.Empty<string[]>()));
    }

    [Fact]
    public void Nested_stars_defer_only_required_objects_and_preserve_field_order()
    {
        var plan = Plan("WITH q AS (SELECT 1 AS n, t.*, 2 AS [End] FROM dbo.T t) " +
            "SELECT *| FROM (SELECT q.* FROM q) d JOIN dbo.U u ON d.Id = u.Id")!;
        Assert.Equal(new[] { "[dbo].[T]", "[dbo].[U]" }, plan.Sources.Select(s => s.ObjectName));
        Assert.Equal("d.n, d.Id, d.[Order], d.[End], u.Id",
            plan.ExpandColumns(new[] { new[] { "Id", "Order" }, new[] { "Id" } }));
        Assert.Null(plan.ExpandColumns(new[] { new[] { "n" }, new[] { "Id" } }));
        Assert.Null(plan.ExpandColumns(new[] { new[] { "n" } }));
    }

    [Fact]
    public void Only_the_requested_source_is_resolved_and_catalog_names_do_not_leak_across_statements()
    {
        const string prelude = "WITH q AS (SELECT 1 AS n) SELECT * FROM q; ";
        var plan = Plan(prelude + "SELECT d.*| FROM (SELECT t.* FROM q t) d JOIN dbo.U u ON u.Id=d.Id")!;
        Assert.Equal("[q]", Assert.Single(plan.Sources).ObjectName);
        Assert.Equal("d.Id", plan.ExpandColumns(new[] { new[] { "Id" } }));
        var qualified = Plan("WITH q AS (SELECT 1 AS n) SELECT *| FROM dbo.q")!;
        Assert.Equal("[dbo].[q]", Assert.Single(qualified.Sources).ObjectName);
    }

    [Fact]
    public void Repeated_cte_references_share_the_same_probe_and_keep_both_aliases()
    {
        var plan = Plan("WITH q AS (SELECT * FROM dbo.T) SELECT *| FROM q x CROSS JOIN q y")!;
        Assert.Single(plan.Sources);
        var columns = plan.ResolveColumns(new[] { new[] { new QuickSqlColumn("Id", "int", "PK") } })!;
        Assert.Equal("x.Id, y.Id", QuickSqlColumn.Render(columns));
        Assert.Equal("y.Id", QuickSqlColumn.Render(columns.Skip(1)));
        Assert.Equal("Id", QuickSqlColumn.Render(columns.Take(1), false));
        Assert.All(columns, c => Assert.Equal("PK", c.Attributes));
        var profile = new FormattingOptions(select: new SelectOptions(SelectColumnLayout.OnePerLine));
        Assert.Equal("x.Id,\n       y.Id", QuickSqlColumn.Render(columns, true, profile, 7));
    }

    [Theory]
    [InlineData("WITH q AS (SELECT 1) SELECT *| FROM q")]
    [InlineData("SELECT *| FROM (SELECT 1 + 1 FROM dbo.T) d")]
    [InlineData("WITH q AS (SELECT 1 n, 2 n) SELECT *| FROM q")]
    [InlineData("WITH q AS (SELECT * FROM q) SELECT *| FROM q")]
    [InlineData("WITH q AS (SELECT 1 n) SELECT * FROM q a JOIN dbo.T b|")]
    [InlineData("SELECT *| FROM (SELECT 1 a, 2 b) d(one)")]
    [InlineData("SELECT *| FROM (SELECT * FROM other.dbo.T) d")]
    [InlineData("CREATE TABLE #t(a int); DROP TABLE #t; SELECT *| FROM #t")]
    [InlineData("CREATE TABLE #t(a int); ALTER TABLE #t ADD b int; SELECT *| FROM #t")]
    [InlineData("DECLARE @t TABLE(id int);\nGO\nSELECT *| FROM @t")]
    [InlineData("SELECT *| FROM (SELECT 1 a) d CROSS JOIN (SELECT 2 b) d")]
    [InlineData("SELECT *| FROM (SELECT a.* FROM dbo.T b) d")]
    public void Unsafe_or_ambiguous_projections_are_left_intact(string sql)
    {
        Assert.Null(Plan(sql));
    }
}
