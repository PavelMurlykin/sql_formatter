using TSqlFormatter.Core.Navigation;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.QueryResults;

namespace TSqlFormatter.Core.Tests;

public sealed class EditorCommandTests
{
    [Fact]
    public void Delayed_edits_require_the_same_snapshot_caret_and_selection()
    {
        var original = new object();
        var edit = new EditorTarget(original, 17, 7, 10);
        Assert.True(edit.Matches(original, 17, 7, 10));
        Assert.False(edit.Matches(new object(), 17, 7, 10));
        Assert.False(edit.Matches(original, 7, 7, 10));
        Assert.False(edit.Matches(original, 17, 17, 0));
        Assert.False(edit.Matches(original, 17, 3, 14));
    }

    private static string? Locate(string marked, EditorCommand command)
    {
        int position = marked.IndexOf('|');
        string sql = marked.Remove(position, 1);
        var span = QueryNavigation.Find(sql, position, command);
        return span == null ? null : sql.Substring(span.Value.StartOffset, span.Value.Length);
    }

    [Theory]
    [InlineData("SELECT N'💾;GO';\r\nBEGIN\n  SE|LECT 2; -- END\nEND;", "SELECT 2;")]
    [InlineData("SELECT 1;\nGO\nSELECT |2;", "SELECT 2;")]
    [InlineData("WITH q AS (SELECT 2 a) SELECT |a FROM q;", "WITH q AS (SELECT 2 a) SELECT a FROM q;")]
    [InlineData("SELECT 5;|", "SELECT 5;")]
    public void Selects_innermost_complete_statement(string input, string expected) =>
        Assert.Equal(expected, Locate(input, EditorCommand.SelectStatement));

    [Theory]
    [InlineData("SELECT 1;\r\nGO\r\nSE|LECT 2;", EditorCommand.PreviousStatement, "SELECT 1;")]
    [InlineData("SELECT 1;|\n-- SELECT 3;\nSELECT 2;", EditorCommand.NextStatement, "SELECT 2;")]
    [InlineData("SELECT x = CA|SE WHEN 1=1 THEN 'END' END;", EditorCommand.MatchPair, "END")]
    [InlineData("BEGIN /*END*/ SELECT CASE WHEN 1=1 THEN 1 END; E|ND;", EditorCommand.MatchPair, "BEGIN")]
    [InlineData("INSERT dbo.T (i, n|ame) VALUES (10,N'yes'), (20,N'no');", EditorCommand.MatchPair, "N'yes'")]
    [InlineData("INSERT dbo.T (i, name) VALUES (10,N'yes'), (20,N'n|o');", EditorCommand.MatchPair, "name")]
    [InlineData("INSERT dbo.T (i, n|ame) VALUES (10);", EditorCommand.MatchPair, null)]
    [InlineData("SELECT 'BEGIN| END';", EditorCommand.MatchPair, null)]
    [InlineData("BEGIN SELECT 1;| SELECT 2; END;", EditorCommand.SelectStatement, "SELECT 1;")]
    [InlineData("BEGIN SELECT 1; SELECT 2;| END;", EditorCommand.PreviousStatement, "SELECT 1;")]
    [InlineData("BEGIN\r\n    SELECT 43 AS a;\r\n    |SELECT 71 AS b;\r\nEND;\r\nGO\r\nWITH q AS (SELECT 1 AS Id, 3 AS Qty) SELECT * FROM q;", EditorCommand.PreviousStatement, "SELECT 43 AS a;")]
    [InlineData("BEGIN TRY SELECT 1; END TRY BE|GIN CATCH THROW; END CATCH", EditorCommand.MatchPair, "END")]
    [InlineData("USE testdb; SELECT |1;", EditorCommand.QualifyNames, null)]
    [InlineData("|SELECT 1;", EditorCommand.PreviousStatement, null)]
    [InlineData("SELECT 1;|", EditorCommand.NextStatement, null)]
    public void Find_destination(string input, EditorCommand kind, string? expected) =>
        Assert.Equal(expected, Locate(input, kind));

    [Theory]
    [InlineData(EditorCommand.Brackets, "a]b", "[a]]b]")]
    [InlineData(EditorCommand.Parentheses, "x + y", "(x + y)")]
    [InlineData(EditorCommand.QuotedText, "O'Brien", "N'O''Brien'")]
    public void Pairs_escape_the_selected_text(EditorCommand kind, string sql, string expected) =>
        Assert.Equal(expected, SqlSurround.Wrap(sql, kind));

    [Theory]
    [InlineData(EditorCommand.TryCatch)]
    [InlineData(EditorCommand.Transaction)]
    [InlineData(EditorCommand.Cte)]
    [InlineData(EditorCommand.Exists)]
    [InlineData(EditorCommand.DerivedTable)]
    public void Wraps_preserve_literal_newlines_and_trailing_comment(EditorCommand kind)
    {
        string result = Assert.IsType<string>(SqlSurround.Wrap("SELECT N'A\nB' AS label; -- ok", kind, "  ", "\n"));
        Assert.Contains("N'A\nB'", result);
        Assert.Contains("-- ok\n", result);
        Assert.DoesNotContain("\r", result);
    }

    [Theory]
    [InlineData("SELECT 1;\nGO\nSELECT 2", EditorCommand.TryCatch)]
    [InlineData("BEGIN TRAN; DELETE dbo.T;", EditorCommand.Transaction)]
    [InlineData("RETURN;", EditorCommand.Transaction)]
    [InlineData("SELECT x FROM t ORDER BY x;", EditorCommand.DerivedTable)]
    [InlineData("SELECT * INTO #t FROM t", EditorCommand.Cte)]
    [InlineData("SELECT 1; SELECT 2;", EditorCommand.Exists)]
    public void Declines_unsafe_wraps(string sql, EditorCommand kind) => Assert.Null(SqlSurround.Wrap(sql, kind));

    [Theory]
    [InlineData("select * from t where id incl", "INCL")]
    [InlineData("where t.id nincl", "NINCL")]
    [InlineData("inscl", "INSCL")]
    [InlineData("select * from (valcl", "VALCL")]
    [InlineData("TTCL", "TTCL")]
    [InlineData("select x.incl", null)]
    [InlineData("SELECT * FROM incl", null)]
    [InlineData("SELECT 'incl", null)]
    [InlineData("-- valcl", null)]
    [InlineData("/* ttcl", null)]
    [InlineData("select @incl", null)]
    public void Clipboard_triggers_obey_token_boundaries(string sql, string? expected)
    {
        var plan = QuickSql.Plan(sql, sql.Length);
        Assert.Equal(expected, plan?.ClipboardKey);
        if (expected != null)
        {
            Assert.True(QuickSql.IsCandidate(sql, sql.Length));
            Assert.Equal(expected.Length, plan!.Span.Length);
        }
    }

    [Fact]
    public void Supplies_names_for_calculated_and_duplicate_fields()
    {
        var cte = SqlSurround.Wrap("SELECT i.Id, i.Id, 1 FROM cte i", EditorCommand.Cte);
        Assert.Contains("WITH cte_ (Id, Column2, Column3)", cte);
        var derived = SqlSurround.Wrap("SELECT SUM(x) FROM dbo.Items", EditorCommand.DerivedTable);
        Assert.Contains("AS t (Column1)", derived);
        Assert.Null(SqlSurround.Wrap("SELECT @x = 1", EditorCommand.DerivedTable));
    }

    [Fact]
    public void Preserves_user_overrides_and_existing_files()
    {
        string path = Path.Combine(Path.GetTempPath(), "sql-snippets-" + Guid.NewGuid().ToString("N"));
        var store = new SnippetStore(path);
        try
        {
            const string sample = "SELECT N'Пример' AS [Текст];";
            store.SaveSelection("sample8", sample);
            var custom = new SnippetShortcuts(store.Load());
            Assert.Equal(sample, QuickSql.Plan("sample8", 7, default, custom)?.SnippetBody);
            Assert.Throws<ArgumentException>(() => store.SaveSelection("Sample8", "SELECT 0"));
            Assert.Throws<ArgumentException>(() => store.SaveSelection("ssf", "SELECT 0"));
            Assert.Throws<ArgumentException>(() => store.SaveSelection("../test", "SELECT 0"));
            var overridden = new SnippetShortcuts(new[] { new SqlSnippet("custom", "incl", sample) });
            Assert.Equal(sample, QuickSql.Plan("incl", 4, default, overridden)?.SnippetBody);
        }
        finally
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }

    [Fact]
    public void Clipboard_fragments_preserve_literals_and_reject_duplicate_headers()
    {
        var data = TsvTable.Parse("Key\tLabel\r\n1\tВася\r\n2\tO'Brien");
        var opts = new QueryResultOptions(true);
        var format = FormattingOptions.Default;
        var values = QueryResultSql.CreateValues(data, opts, format);
        Assert.StartsWith("VALUES", values, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("O''Brien", values);
        Assert.EndsWith(")", values);
        var temp = QueryResultSql.CreateTempTable(data, opts, format);
        Assert.Contains("#Clipboard", temp);
        Assert.Contains("Label", temp);
        Assert.Contains("NOT IN", QueryResultSql.CreateNotIn(TsvTable.Parse("1\n2"), new(), format));
        Assert.Throws<ResultDataException>(() => QueryResultSql.CreateTempTable(TsvTable.Parse("x\tx\n1\t2"), opts, format));
    }
}
