using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class ProfileAWhitespaceTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    private static string Format(string source, FormattingOptions? options = null)
    {
        options ??= Profile;
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest(dialect: SqlDialectVersion.Sql2019);
        var first = formatter.Format(source, options, request);
        Assert.True(first.ParseSucceeded);
        Assert.Empty(first.Diagnostics);
        var second = formatter.Format(first.Text, options, request);
        Assert.Empty(second.Diagnostics);
        Assert.False(second.Changed);
        return first.Text;
    }

    [LocalProfilesFact]
    public void Comment_spacing_is_opt_in_and_checked_against_the_exact_expected_text()
    {
        const string input = "PRINT 1; --note  here  \r\n/* text  \r\n\tmore */\r\n";
        var profile = Profile.With(rules: Profile.Rules.With("layout.combineCommentGroups", RuleValue.FromBoolean(false)));
        const string key = "layout.normalizeCommentWhitespace";
        Assert.False(FormattingOptions.Default.Rules.Get(key).Boolean);
        Assert.True(profile.Rules.Get(key).Boolean);
        var disabled = profile.With(rules: profile.Rules.With(key, RuleValue.FromBoolean(false)));
        Assert.Contains("--note  here  \r\n/* text  \r\n\tmore */", Format(input, disabled));
        var sql = Format(input, profile);
        Assert.Contains("-- note  here\r\n/* text\r\n    more */", sql);
        var parser = new ScriptDomSqlParser();
        SqlParseResult Parse(string s) => parser.Parse(s, SqlDialectVersion.Sql2019);
        Assert.True(SqlTokenSafety.PreservesTokens(Parse(input), Parse(sql), profile));
        Assert.False(SqlTokenSafety.PreservesTokens(Parse(input), Parse(sql.Replace("note", "gone")), profile));
        Assert.False(SqlTokenSafety.PreservesTokens(Parse(input), Parse(sql.Replace("note  here", "note here")), profile));
    }

    [LocalProfilesFact]
    public void Tabs_obey_column_stops_outside_literals_names_and_disabled_regions()
    {
        const string keep = "-- SQL Prompt formatting off\r\n\tPRINT 1;  --old\ttext  \r\n-- SQL Prompt formatting on";
        const string literal = "N'a\tb  \r\n\tend'";
        var output = Format("PRINT\t1; -- abc\tdef  \r\n" + keep + "\r\nSELECT " + literal + " AS [a\tb];\r\n");
        Assert.Contains("PRINT   1;", output);
        Assert.Contains(keep, output);
        Assert.Contains(literal, output);
        Assert.Contains("[a\tb]", output);
        Assert.DoesNotContain("abc\t", output);
        Assert.DoesNotContain('\uFEFF', output);
    }

    [LocalProfilesFact]
    public void Tabs_at_assignment_and_comment_boundaries_become_one_space()
    {
        const string input = "--#region\tmy section\r\nSET @x\t\t= 3;\r\nSELECT @a\t= 1, @b\t=\t2; --\t# Id\r\n"
            + "/*\tJOIN\tleft side\t*/\r\n--#endregion\r\n---------\r\n";
        var sql = Format(input);
        Assert.Contains("SET @x = 3", sql);
        Assert.Contains("@a = 1", sql);
        Assert.Contains("@b = 2", sql);
        Assert.Contains("-- # Id", sql);
        Assert.Contains("/* JOIN left side */", sql);
        Assert.Contains("--#region\tmy section", sql);
        Assert.Contains("-- ======\r\n", sql);
    }

    [LocalProfilesFact]
    public void Removes_padding_inside_single_line_pairs_without_joining_comments_or_sql_lines()
    {
        var sql = Format("SELECT convert( datetime, '20010101' ) AS d, cast( 1 AS numeric( 18, 2 ) ) AS n "
            + "FROM dbo.rows_for( @id ) AS t WHERE t.x IN ( 1, 2 ); --list\r\n");
        Assert.Contains("CONVERT(DATETIME, '20010101')", sql);
        Assert.Contains("NUMERIC(18, 2)", sql);
        Assert.Contains("dbo.rows_for(@id)", sql);
        Assert.Contains("-- list", sql);
    }

    [LocalProfilesFact]
    public void Expanded_spacing_preserves_negation_parentheses_and_quoted_data()
    {
        const string literal = "N' t . col AND(1=1) /*abc*/\t'";
        var sql = Format("\r\n\r\nSELECT t . col FROM dbo . items AS t\r\n"
            + "WHERE (NOT EXISTS (SELECT 1 FROM dbo.log_rows) AND(t . name=" + literal + " OR  t.id=2));");
        Assert.StartsWith("SELECT", sql);
        Assert.Contains("t.col", sql);
        Assert.Contains("dbo.items", sql);
        Assert.Contains("(NOT EXISTS", sql);
        Assert.DoesNotContain("AND(t.name", sql);
        Assert.DoesNotContain("OR  t", sql);
        Assert.Contains(literal, sql);
    }

    [LocalProfilesFact]
    public void Expanded_lists_keep_parameter_names_and_types_aligned_across_comments()
    {
        var sql = Format("CREATE  PROCEDURE dbo.p\r\n    @first INT=1\r\n    , -- name\r\n"
            + "            @next INT=2\r\nAS\r\nBEGIN\r\n    PRINT @first;\r\nEND;");
        Assert.StartsWith("CREATE PROCEDURE", sql);
        Assert.Contains("@first INT = 1", sql);
        Assert.Contains(", -- name\r\n    @next  INT = 2", sql);
    }

    [LocalProfilesFact]
    public void Comments_do_not_shift_the_next_declaration_or_execute_comma()
    {
        var sql = Format("DECLARE\r\n-- names\r\n @first INT\r\n    , @second INT;\r\n"
            + "EXEC dbo.p @first = @first -- value\r\n                , @second = @second;");
        Assert.Contains("-- names\r\n    @first", sql);
        Assert.Contains("-- value\r\n    , @second", sql);
    }

    [LocalProfilesTheory]
    [InlineData("/*abc  def*/", "/* abc  def */")]
    [InlineData("/*text\r\n  note\r\n*/", "/*\r\ntext\r\n  note\r\n*/")]
    [InlineData("/*\r\none\r\n\r\n\r\n\r\ntwo */", "/*\r\none\r\n\r\n\r\ntwo\r\n*/")]
    [InlineData("/*+keep*/", "/*+keep*/")]
    [InlineData("/**doc*/", "/**doc*/")]
    [InlineData("/*a /*b*/ c*/", "/*a /*b*/ c*/")]
    public void Block_comment_changes_only_whitespace_and_respects_opt_out(string input, string expected)
    {
        var source = input + "\r\nPRINT 1;";
        Assert.Contains(expected, Format(source));
        var profile = Profile;
        var disabled = profile.With(rules: profile.Rules.With("layout.normalizeCommentWhitespace", RuleValue.FromBoolean(false)));
        Assert.Contains(input, Format(source, disabled));
    }

    [LocalProfilesFact]
    public void Contextual_keywords_and_builtins_leave_names_and_dynamic_sql_intact()
    {
        const string literal = "N'select cast(1 as int), error_message()'";
        var sql = Format("begin try\r\nselect try, catch, throw, charindex, t.host_name, dbo.replicate(2), "
            + "cast(1 as int), iif(1=1,2,3), charindex('a', 'abc') from dbo.log_table as t;\r\n"
            + "exec(" + literal + ");\r\nend try\r\nbegin catch\r\nprint error_message();\r\nthrow;\r\nend catch;");
        foreach (var phrase in new[] { "BEGIN TRY", "END TRY", "BEGIN CATCH", "END CATCH", "THROW;",
            "CAST(", "IIF(", "CHARINDEX(", "ERROR_MESSAGE()", "dbo.replicate(", "t.host_name", literal,
            "try", "catch", "throw", "charindex" })
            Assert.Contains(phrase, sql);
    }
}
