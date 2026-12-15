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

    [Theory]
    [InlineData("archived")]
    [InlineData("discount")]
    [InlineData("make_note")]
    [InlineData("measure")]
    [InlineData("merge_stamp")]
    [InlineData("queue_view")]
    [InlineData("report_items")]
    [InlineData("search_items")]
    [InlineData("submit_task")]
    [InlineData("task_flags")]
    public void File_is_parseable_token_safe_and_stable(string name)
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

        var parser = new ScriptDomSqlParser();
        Assert.True(SqlTokenSafety.PreservesTokens(parser.Parse(input, SqlDialectVersion.Sql2019),
            parser.Parse(first.Text, SqlDialectVersion.Sql2019), Profile));
    }

    [Fact]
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

    [Theory]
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

    [Fact]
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
