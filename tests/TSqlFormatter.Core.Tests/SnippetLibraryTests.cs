using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class SnippetLibraryTests
{
    private static QuickSql? Plan(string sql, SnippetShortcuts? catalog = null)
        => QuickSql.Plan(sql, sql.Length, shortcuts: catalog);

    [Fact]
    public void Every_trigger_has_one_owner_and_all_fields_survive_layout()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var snippets = SnippetStore.BuiltIn;
        Assert.InRange(snippets.Count, 70, 100);
        Assert.Equal(8, snippets.Select(s => s.Category).Distinct().Count());
        foreach (var snippet in snippets)
        {
            foreach (var key in snippet.Triggers)
            {
                Assert.True(seen.Add(key), key);
                Assert.Equal(snippet.Body, Plan(key.ToUpperInvariant())?.SnippetBody);
            }
            var plain = SnippetExpander.Expand(snippet.Body);
            var formatted = SnippetFormatting.Prepare(snippet.Body, FormattingOptions.Default);
            Assert.DoesNotContain("__qsf", formatted.Text);
            Assert.Equal(plain.Parameters.Select(p => plain.Text.Substring(p.StartOffset, p.Length)),
                formatted.Parameters.Select(p => formatted.Text.Substring(p.StartOffset, p.Length)));
            Assert.Equal(plain.Cursor.HasValue, formatted.Cursor.HasValue);
            if (snippet.Body.EndsWith(" ", StringComparison.Ordinal)) Assert.EndsWith(" ", formatted.Text);
        }
    }

    [Theory]
    [InlineData("SELECT now", "GETDATE()$cursor$")]
    [InlineData("SELECT 1; dbname", "SELECT DB_NAME();")]
    [InlineData("SELECT * FROM A leftjoin", "LEFT JOIN ")]
    [InlineData("SELECT a FROM A orderby", "ORDER BY $columns$")]
    [InlineData("SELECT 1; sessionid", "SELECT @@SPID;")]
    public void Context_and_aliases(string sql, string body) => Assert.Equal(body, Plan(sql)?.SnippetBody);

    [Theory]
    [InlineData("SELECT dbo.now")]
    [InlineData("SELECT * FROM dbname")]
    [InlineData("SELECT 'now")]
    [InlineData("SELECT 1 AS rn")]
    [InlineData("-- leftjoin")]
    [InlineData("SELECT [now")]
    public void Protects_existing_sql(string sql) => Assert.Null(Plan(sql));

    [Fact]
    public void Layout_applies_active_case_and_keeps_field_names_and_selection_opaque()
    {
        var lower = FormattingOptions.Default.With(keywords: new KeywordOptions(KeywordCase.Lower),
            indent: new IndentOptions(2));
        var result = SnippetFormatting.Prepare("SELECT $CaseID$ FROM $SourceName$;", lower);
        Assert.StartsWith("select", result.Text);
        Assert.Contains("from", result.Text);
        Assert.Equal(new[] { "CaseID", "SourceName" },
            result.Parameters.Select(p => result.Text.Substring(p.StartOffset, p.Length)));
        Assert.Equal("select * from ", SnippetFormatting.Prepare("SELECT * FROM ", lower).Text);
        var selection = "SELECT N'$DontExpand$';";
        var wrap = SnippetFormatting.Prepare("BEGIN\n    $selected$$cursor$\nEND", lower, selection, "  ", "\n");
        Assert.Equal("begin\n    " + selection + "\n  end", wrap.Text);
        Assert.Empty(wrap.Parameters);
        Assert.Equal(wrap.Text.IndexOf("\n  end", StringComparison.Ordinal), wrap.Cursor);
    }

    [Fact]
    public void Final_cursor_follows_edits_to_earlier_fields()
    {
        var snippet = SnippetExpander.Expand("($first$)$cursor$ + $second$");
        var nav = new SnippetNavigation(snippet, 10);
        Assert.True(nav.TryChange(11, 5, 1));
        Assert.Equal(13, nav.End);
        Assert.True(nav.Move(false));
        Assert.True(nav.TryChange(nav.Current.StartOffset, nav.Current.Length, 7));
        Assert.Equal(13, nav.End);
        Assert.False(nav.Move(false));
    }

    [Fact]
    public void Override_inherits_synonyms_and_specific_alias_can_be_reassigned()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.json"), """
                [{"name":"One","shortcut":"GD","body":"1","aliases":["mydate"],"category":"Team"},
                 {"name":"Two","shortcut":"NOW","body":"2"}]
                """);
            var list = new SnippetStore(dir).Load();
            var shortcuts = new SnippetShortcuts(list);
            Assert.Equal("1", Plan("SELECT getdate", shortcuts)?.SnippetBody);
            Assert.Equal("1", Plan("mydate", shortcuts)?.SnippetBody);
            Assert.Equal("2", Plan("now", shortcuts)?.SnippetBody);
            Assert.Equal("Team", list.Single(x => x.Name == "One").Category);
            Assert.Single(list.Where(x => x.Triggers.Contains("now", StringComparer.OrdinalIgnoreCase)));
        }
        finally { Directory.Delete(dir, true); }
    }
}
