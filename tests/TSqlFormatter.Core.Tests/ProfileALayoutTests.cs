using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class ProfileALayoutTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    private static FormatResult Format(string source, FormatRequest request) =>
        new ScriptDomSqlFormatter().Format(source, Profile, request);

    [LocalProfilesTheory]
    [InlineData("archived", "\r\n\r\n    UNION\r\n\r\n")]
    [InlineData("discount", "* -- weight")]
    [InlineData("make_note", ")\r\n               );")]
    [InlineData("measure", "AS\r\n    BEGIN\r\n")]
    [InlineData("merge_stamp", "SELECT @stamp =\r\n        CONVERT(DATETIME\r\n                   , CONVERT")]
    [InlineData("queue_view", "AS\r\n    SELECT\r\n")]
    [InlineData("report_items", "\r\n/*\r\ns.previous_amount,")]
    [InlineData("search_items", "'paper'/* alternate items */\r\n        )")]
    [InlineData("submit_task", "@skip      BIT\r\n    , @batch   dbo.items READONLY\r\n    , @item_id INT")]
    [InlineData("task_flags", "-- input\r\n                                                     -- continued")]
    public void Expanded_layout_is_token_safe_and_stable(string name, string expected)
    {
        string file = $"dbo.{name}.sql";
        string input = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileALayout", file));
        var request = FormatRequest.ForFile(file, SqlDialectVersion.Sql2019);
        var first = Format(input, request);
        var second = Format(first.Text, request);
        Assert.True(first.ParseSucceeded && second.ParseSucceeded);
        Assert.Empty(first.Diagnostics);
        Assert.Empty(second.Diagnostics);
        Assert.False(second.Changed);
        Assert.Equal(first.Text, second.Text);
        Assert.Contains(expected, first.Text);

        var parser = new ScriptDomSqlParser();
        Assert.True(SqlTokenSafety.PreservesTokens(parser.Parse(input, SqlDialectVersion.Sql2019),
            parser.Parse(first.Text, SqlDialectVersion.Sql2019), Profile));
    }

    [LocalProfilesFact]
    public void Unary_signs_bind_to_expressions_without_combining_two_minus_tokens()
    {
        const string input = "SELECT - CASE WHEN @n = 1 THEN 1 ELSE 2 END AS amount, 2- - 3 AS delta, - -@n AS nested;";
        var result = Format(input, new FormatRequest());
        Assert.Empty(result.Diagnostics);
        Assert.Contains("-CASE WHEN", result.Text);
        Assert.Contains("2 - -3 AS delta", result.Text);
        Assert.Contains("- -@n AS nested", result.Text);
        Assert.Equal(result.Text, Format(result.Text, new FormatRequest()).Text);
    }

    [LocalProfilesFact]
    public void Expanded_predicate_keeps_not_with_open_and_trailing_comment_with_close()
    {
        const string input = "SELECT id FROM dbo.items WHERE enabled = 1 AND (NOT EXISTS "
            + "(SELECT 1 FROM dbo.log AS l WHERE l.id = items.id) OR state_code = 7) -- continue\r\nAND id > 0;";
        var result = Format(input, new FormatRequest());
        Assert.Empty(result.Diagnostics);
        Assert.Contains("\r\n    (NOT EXISTS (SELECT", result.Text);
        Assert.Contains("\r\n        OR state_code = 7\r\n    ) -- continue", result.Text);
        Assert.Equal(result.Text, Format(result.Text, new FormatRequest()).Text);
    }

    [LocalProfilesFact]
    public void Whitespace_in_literals_and_protected_text_is_preserved_in_nested_branches()
    {
        const string literal = "N'left\t  right  \r\n    tail'";
        const string guarded = "\r\n\tSET @label=CASE WHEN @n=1 THEN N'a' ELSE N'b' END;  \r\n";
        const string source = "IF @n > 0\r\nBEGIN\r\n-- SQL Prompt formatting off" + guarded
            + "-- SQL Prompt formatting on\r\nEND\r\nELSE IF @n = 0\r\nBEGIN\r\n"
            + "SET @label = CASE WHEN @n = 0 THEN CASE WHEN @flag = 1 THEN " + literal
            + " ELSE N'x' END ELSE N'y' END; -- preserve  this\r\nEND;\r\n";
        var result = Format(source, new FormatRequest());
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.Contains(guarded, result.Text);
        Assert.Contains(literal, result.Text);
        Assert.Contains("-- preserve  this", result.Text);
        Assert.Equal(result.Text, Format(result.Text, new FormatRequest()).Text);
    }

    [LocalProfilesTheory]
    [InlineData("'a  b'")]
    [InlineData("/* item */")]
    [InlineData("@label")]
    public void Selection_cutting_a_token_does_not_change_the_document(string token)
    {
        const string source = "select 0; set @label = 'a  b' /* item */; select 2;";
        int start = source.IndexOf(token, StringComparison.Ordinal) + 1;
        var span = new SqlTextSpan(start, source.LastIndexOf(';') - start);
        var result = new EditorSqlFormatter().Format(source, Profile, span);
        Assert.False(result.Changed);
        Assert.Empty(result.Edits);
        Assert.Equal(source, result.Text);
        Assert.Contains(result.Diagnostics, d => d.Code == "TSF3003");
    }

    [LocalProfilesFact]
    public void Formatting_one_statement_keeps_other_branches_and_trailing_comment_intact()
    {
        const string prefix = "if @ready=1 begin ";
        const string selection = "select 1 as value;";
        const string suffix = " -- untouched  comment\r\nend else begin select 2 as value; end;";
        var span = new SqlTextSpan(prefix.Length, selection.Length);
        var result = new EditorSqlFormatter().Format(prefix + selection + suffix, Profile, span);
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.True(result.Changed);
        Assert.StartsWith(prefix, result.Text);
        Assert.EndsWith(suffix, result.Text);
        Assert.All(result.Edits, edit => Assert.True(edit.Span.StartOffset >= span.StartOffset &&
            edit.Span.EndOffset <= span.EndOffset));
    }
}
