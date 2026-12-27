using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class QuickSqlShortcutTests
{
    private static QuickSql? Plan(string sql, SnippetShortcuts? shortcuts = null)
    {
        int caret = sql.IndexOf('|');
        string text = sql.Remove(caret, 1);
        return QuickSql.IsCandidate(text, caret, shortcuts) ? QuickSql.Plan(text, caret, shortcuts: shortcuts) : null;
    }

    [Theory]
    [InlineData("ST5|", "SELECT TOP (5) * FROM ")]
    [InlineData("select 1;\r\n  st250|;", "SELECT TOP (250) * FROM ")]
    [InlineData("SELECT 1\nGO\nSt50000|", "SELECT TOP (50000) * FROM ")]
    [InlineData("st00021|\nFROM", "SELECT TOP (21) * FROM ")]
    [InlineData("st0|", "SELECT TOP (0) * FROM ")]
    [InlineData("ST9223372036854775807|", "SELECT TOP (9223372036854775807) * FROM ")]
    [InlineData("scf|", "SELECT COUNT(*) FROM ")]
    [InlineData("Sf|", "SELECT $columns$ FROM $source$")]
    public void Expands_only_the_trigger_without_metadata(string sql, string expected)
    {
        var request = Assert.IsType<QuickSql>(Plan(sql));
        Assert.Equal(expected, request.SnippetBody);
        Assert.Equal(sql.IndexOf('|'), request.Span.EndOffset);
        Assert.Empty(request.Sources);
    }

    [Fact]
    public void Recognizes_all_builtin_shortcuts_including_sql_keywords()
    {
        foreach (var snippet in SnippetStore.BuiltIn)
        {
            var key = snippet.Shortcut.ToUpperInvariant();
            var request = Assert.IsType<QuickSql>(Plan("  " + key + "|"));
            Assert.Equal(2, request.Span.StartOffset);
            Assert.Equal(key.Length, request.Span.Length);
            Assert.Equal(snippet.Body, request.SnippetBody);
        }
    }

    [Theory]
    [InlineData("ST|")]
    [InlineData("ST-7|")]
    [InlineData("ST9223372036854775808|")]
    [InlineData("ST5|00")]
    [InlineData("st20x|")]
    [InlineData("ST55|_tmp")]
    [InlineData("@sf|")]
    [InlineData("#sf|")]
    [InlineData("dbo. scf|")]
    [InlineData("xx$sf|")]
    [InlineData("SELECT 1 AS sf|")]
    [InlineData("SELECT * FROM st5|")]
    [InlineData("/* SELECT */ -- ST25|")]
    [InlineData("/* nested /* sql */\nSF|\n*/")]
    [InlineData("SELECT N'it''s\nst5|'")]
    [InlineData("SELECT \"SF|\"")]
    [InlineData("SELECT [SF|]")]
    [InlineData("SELECT * FROM dbo.T WHERE t.a = 2|")]
    [InlineData("SELECT * FROM dbo.T\n    |")]
    [InlineData("ssf |")]
    [InlineData("unknown|")]
    public void Leaves_other_tabs_to_the_editor(string sql) => Assert.Null(Plan(sql));

    [Fact]
    public void Explicit_shortcuts_take_priority_over_generated_ones_and_names_are_not_triggers()
    {
        var shortcuts = new SnippetShortcuts(SnippetStore.BuiltIn.Concat(new[]
        {
            new SqlSnippet("Custom", "St25", "SELECT $value$"),
            new SqlSnippet("Override", "ssf", "SELECT 42"),
            new SqlSnippet("Clock", "время", "SYSDATETIME()"),
            new SqlSnippet("Unbound", "", "never"),
            new SqlSnippet("Empty", "empty", "")
        }));
        Assert.Equal("SELECT $value$", Plan("ST25|", shortcuts)?.SnippetBody);
        Assert.Equal("SELECT 42", Plan("SSF|", shortcuts)?.SnippetBody);
        Assert.Equal("SYSDATETIME()", Plan("SELECT Время|", shortcuts)?.SnippetBody);
        Assert.Null(Plan("unbound|", shortcuts));
        Assert.Null(Plan("empty|", shortcuts));
        Assert.Null(Plan("SELECT N'время|'", shortcuts));
        Assert.Null(Plan("SELECT /* время| */", shortcuts));
        Assert.Null(Plan("dbo. время|", shortcuts));
        Assert.Null(Plan("SELECT @время|", shortcuts));
    }

    [Fact]
    public void Navigation_tracks_replacements_deletions_and_reverse_motion()
    {
        var snippet = SnippetExpander.Expand("SELECT $columns$ FROM $source$;");
        var session = new SnippetNavigation(snippet, 6);
        Assert.Equal(13, session.Current.StartOffset);
        Assert.True(session.TryChange(13, 7, 1));
        Assert.True(session.TryChange(14, 0, 4));
        Assert.True(session.Move(false));
        Assert.Equal(24, session.Current.StartOffset);
        Assert.True(session.TryChange(24, 6, 0));
        Assert.Equal(0, session.Current.Length);
        Assert.True(session.TryChange(24, 0, 9));
        Assert.Equal(34, session.End);
        Assert.True(session.Move(true));
        Assert.Equal(5, session.Current.Length);
        Assert.True(session.TryChange(13, 5, 1));
        Assert.True(session.Move(false));
        Assert.Equal(20, session.Current.StartOffset);
        Assert.Equal(9, session.Current.Length);
        Assert.False(session.Move(false));
        Assert.Equal(30, session.End);
        Assert.True(session.Move(false, cycle: true));
        Assert.Equal(13, session.Current.StartOffset);
    }

    [Fact]
    public void An_external_edit_or_selection_is_not_part_of_the_field()
    {
        var session = new SnippetNavigation(SnippetExpander.Expand("$one$.$two$"), 0);
        Assert.False(session.TryChange(0, 7, 2));
        Assert.False(session.Contains(0, 4));
        Assert.True(session.Contains(3, 3));
        Assert.True(session.Move(true));
        Assert.Equal(4, session.Current.StartOffset);
        Assert.False(session.TryChange(3, 0, 5));
        Assert.False(session.TryChange(4, 4, 0));
        Assert.True(session.Contains(4, 7));
    }
}
