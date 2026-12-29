using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class CommandGenerationTests
{
    private static QuickSql? Plan(string sql) => QuickSql.Plan(sql.Replace("|", ""), sql.IndexOf('|'));

    [Theory]
    [InlineData("insert dbo.T|", SqlCommandKind.Insert)]
    [InlineData("INSERT INTO [dbo].[a]]b]|;", SqlCommandKind.Insert)]
    [InlineData("select 1;\nUPDATE T|", SqlCommandKind.Update)]
    [InlineData("EXECUTE dbo.p| -- arguments", SqlCommandKind.Execute)]
    [InlineData("GO\nALTER proc dbo.p|", SqlCommandKind.Procedure)]
    [InlineData("ALTER VIEW dbo.v|", SqlCommandKind.View)]
    [InlineData("alter function dbo.f|", SqlCommandKind.Function)]
    [InlineData("ALTER TRIGGER dbo.tr|", SqlCommandKind.Trigger)]
    public void Plan_only_replaces_the_command(string text, SqlCommandKind kind)
    {
        int position = text.IndexOf('|');
        Assert.True(QuickSql.IsCandidate(text.Replace("|", ""), position));
        var plan = Assert.IsType<QuickSql>(Plan(text));
        Assert.Equal(kind, plan.Command);
        Assert.Equal(position, plan.Span.EndOffset);
        Assert.Single(plan.Sources);
        if (text.Contains("]]")) Assert.Equal("[dbo].[a]]b]", plan.Sources[0].ObjectName);
    }

    [Theory]
    [InlineData("UPDATE dbo.T| SET x = 1")]
    [InlineData("EXEC dbo.p| @i = 1")]
    [InlineData("EXEC dbo.p @i|")]
    [InlineData("SELECT 'UPDATE dbo.T|'")]
    [InlineData("-- EXEC dbo.p|")]
    [InlineData("USE test; EXEC dbo.p|")]
    [InlineData("INSERT INTO a.dbo.T|")]
    [InlineData("UPDATE #local|")]
    [InlineData("UPDATE dbo./* note */T|")]
    [InlineData("UPDATE dbo.T|est")]
    [InlineData("ALTER TABLE dbo.T|")]
    [InlineData("SELECT 1; ALTER PROC dbo.p|")]
    [InlineData("ALTER PROC dbo.p|; SELECT 1")]
    [InlineData("ALTER VIEW dbo.v|\nAS SELECT 1")]
    [InlineData("INSERT INTO dbo.t|(x)")]
    [InlineData("UPDATE @items|")]
    public void Rejects_unsafe_or_complete_statements(string text) => Assert.Null(Plan(text));

    [Theory]
    [InlineData("SELECT a.Id AS a, Name=b.Title, COUNT(*) n FROM a JOIN b ON a.id=b.id GB|", "a.Id, b.Title")]
    [InlineData("SELECT DATEPART(year, d) yr, MIN(v)+MAX(v), 1 flag FROM t GB|;", "DATEPART(year, d)")]
    [InlineData("SELECT a, a, COUNT_BIG(*) FROM t WHERE b>0 gb| ORDER BY a", "a")]
    [InlineData("WITH q AS (SELECT * FROM t) SELECT q.a, SUM(x) FROM q GB|", "q.a")]
    public void Group_by_uses_expressions_without_aliases(string sql, string expected) =>
        Assert.Equal("GROUP BY " + expected, Plan(sql)?.GroupBy);

    [Theory]
    [InlineData("SELECT a, SUM(v) OVER(PARTITION BY b) FROM t GB|")]
    [InlineData("SELECT a, SUM(x)+b FROM t GB|")]
    [InlineData("SELECT *, COUNT(*) FROM t GB|")]
    [InlineData("SELECT COUNT(*) FROM t GB|")]
    [InlineData("SELECT a, (SELECT TOP 1 x FROM t) FROM s GB|")]
    [InlineData("SELECT a FROM t GROUP BY a GB|")]
    public void Ambiguous_grouping_keeps_the_editable_template(string sql) =>
        Assert.Equal("GROUP BY $columns$", Plan(sql)?.SnippetBody);

    [Fact]
    public void Never_write_a_renamed_module_or_evaluate_template_markers()
    {
        var target = new CatalogObject(8, 1, "v", "V", DateTime.Today, true);
        var db = new DatabaseCatalog(new() { [1] = "dbo" }, new(), new() { [8] = target },
            new(), new(), new(), new(), new(), new());
        ExpandedSnippet? Render(string? text) => db.Generate(target, SqlCommandKind.View, text, false, false, default);
        Assert.Null(Render(null));
        Assert.Null(Render("CREATE VIEW other.v AS SELECT 1 AS x"));
        Assert.Null(Render("CREATE VIEW dbo.old AS SELECT 1 AS x"));
        Assert.Equal("ALTER VIEW [dbo].v AS SELECT 1 AS x", Render("CREATE VIEW v AS SELECT 1 AS x")?.Text);
        Assert.Null(Render("CREATE VIEW dbo.v AS SELECT 1 AS x;\nGO\nDROP TABLE dbo.t"));
        const string body = " VIEW dbo.v AS SELECT '$cursor$ CREATE VIEW' AS [x]";
        var edit = Assert.IsType<ExpandedSnippet>(Render("-- CREATE\r\nCREATE OR ALTER" + body));
        Assert.Equal("-- CREATE\r\nALTER" + body, edit.Text);
        Assert.Empty(edit.Parameters);
    }
}
