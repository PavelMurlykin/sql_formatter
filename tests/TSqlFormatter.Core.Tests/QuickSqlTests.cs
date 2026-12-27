using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class QuickSqlTests
{
    private static QuickSql? Plan(string sql) => QuickSql.Plan(sql.Replace("|", ""), sql.IndexOf('|'));

    [Theory]
    [InlineData("ssf|")]
    [InlineData("  SsF|")]
    [InlineData("-- note\nSSF|\n")]
    [InlineData("SELECT 1;\nSSF|")]
    [InlineData("SELECT 1\nGO\nssf|")]
    public void Shortcut_replaces_only_the_token(string text)
    {
        var request = Assert.IsType<QuickSql>(Plan(text));
        Assert.Equal(QuickSqlAction.Snippet, request.Action);
        Assert.Equal("SELECT * FROM ", request.SnippetBody);
        Assert.Equal(text.IndexOf('|') - 3, request.Span.StartOffset);
        Assert.Equal(3, request.Span.Length);
        Assert.Empty(request.Sources);
    }

    [Theory]
    [InlineData("|")]
    [InlineData("ssfx|")]
    [InlineData("ssf|x")]
    [InlineData("xssf|")]
    [InlineData("SELECT ssf|")]
    [InlineData("FROM dbo.ssf|")]
    [InlineData("-- ssf|")]
    [InlineData("/*\nssf|\n*/")]
    [InlineData("SELECT 'abc\nssf|'")]
    [InlineData("SELECT [ssf|]")]
    [InlineData("SELECT COUNT(*|) FROM dbo.Orders")]
    [InlineData("SELECT 2 *| 3")]
    [InlineData("SELECT '*|'")]
    [InlineData("SELECT *| FROM #orders")]
    [InlineData("SELECT *| FROM @orders")]
    [InlineData("SELECT *| FROM other.dbo.Orders")]
    [InlineData("SELECT *| FROM (SELECT 1 AS x) AS sub")]
    [InlineData("SELECT a.*| FROM dbo.Orders b")]
    [InlineData("SELECT *| FROM dbo.Orders a, dbo.Other a")]
    [InlineData("SELECT o./*keep*/ *| FROM dbo.Orders o")]
    [InlineData("WITH q AS (SELECT 1 AS n) SELECT *| FROM q")]
    [InlineData("USE AnotherDb; SELECT *| FROM dbo.Orders")]
    [InlineData("SELECT * FROM dbo.T a JOIN dbo.Other b| ON b.Id = a.Id")]
    [InlineData("SELECT * FROM dbo.T a CROSS JOIN dbo.U b|")]
    [InlineData("SELECT * FROM dbo.T a JOIN dbo.Other b ON b.Id = a.Id|")]
    [InlineData("SELECT * FROM dbo.T a JOIN dbo.Other b -- on|")]
    public void Non_triggers_are_left_to_the_editor(string text) => Assert.Null(Plan(text));

    [Theory]
    [InlineData("SELECT |* FROM dbo.Customers c LEFT JOIN dbo.Orders AS o ON o.CustomerId = c.Id")]
    [InlineData("SELECT *| FROM dbo.Customers c, dbo.Orders AS o")]
    public void Expands_star_in_source_order_and_quotes_names(string sql)
    {
        var plan = Assert.IsType<QuickSql>(Plan(sql));
        Assert.Equal(QuickSqlAction.Columns, plan.Action);
        Assert.Equal(new[] { "[dbo].[Customers]", "[dbo].[Orders]" }, plan.Sources.Select(s => s.ObjectName));
        Assert.Equal("c.Id, c.[Order], o.Id, o.[a]]b]",
            plan.ExpandColumns(new[] { new[] { "Id", "Order" }, new[] { "Id", "a]b" } }));
        Assert.Null(plan.ExpandColumns(new[] { new[] { "Id" }, Array.Empty<string>() }));
        Assert.Equal(1, plan.Span.Length);
    }

    [Fact]
    public void Qualified_star_targets_only_its_alias_and_query_scope()
    {
        const string sql = "SELECT * FROM (SELECT [a b].*|, b.Id FROM [x]]y] AS [a b] JOIN T b ON b.Id = [a b].Id) q";
        var plan = Assert.IsType<QuickSql>(Plan(sql));
        Assert.Equal("[x]]y]", Assert.Single(plan.Sources).ObjectName);
        Assert.Equal("[a b].Id, [a b].Name", plan.ExpandColumns(new[] { new[] { "Id", "Name" } }));
        Assert.Equal("[a b].*", sql.Substring(plan.Span.StartOffset, plan.Span.Length));
    }

    [Fact]
    public void Join_requires_one_relationship_and_preserves_composite_key_order()
    {
        const string sql = "SELECT * FROM dbo.Customers AS c JOIN dbo.Regions r ON r.Id = c.RegionId LEFT JOIN dbo.Orders AS o|;";
        var plan = Assert.IsType<QuickSql>(Plan(sql));
        Assert.Equal(QuickSqlAction.JoinCondition, plan.Action);
        Assert.Equal(sql.IndexOf('|'), plan.Span.StartOffset);
        Assert.Equal(0, plan.Span.Length);
        var key = new QuickSqlKey(7, 0, "CustomerId", "Id");
        Assert.Equal(" ON o.CustomerId = c.Id", plan.ExpandJoin(new[] { key }));
        Assert.Equal(" ON o.CustomerId = c.Id AND o.Site = c.Site",
            plan.ExpandJoin(new[] { key, new QuickSqlKey(7, 0, "Site", "Site") }));
        Assert.Null(plan.ExpandJoin(Array.Empty<QuickSqlKey>()));
        Assert.Null(plan.ExpandJoin(new[] { key, new QuickSqlKey(8, 0, "OwnerId", "Id") }));
        Assert.Null(plan.ExpandJoin(new[] { key, new QuickSqlKey(7, 1, "CustomerId", "Id") }));
    }
}
