using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class CommentGroupTests
{
    private const string Combine = "layout.combineCommentGroups";
    private const string Quote = "layout.quoteCommentedStarProjection";
    private const string Group = "-- First\r\n-- Second\r\n-- --and third";
    private const string Expected = "/*\r\n    First\r\n    Second\r\n    --and third\r\n*/";
    private static FormattingOptions Enabled(bool quote = false) => FormattingOptions.Default.With(
        rules: FormattingOptions.Default.Rules.With(Combine, RuleValue.FromBoolean(true))
            .With(Quote, RuleValue.FromBoolean(quote)));

    [Fact]
    public void Combines_three_lines_and_retains_the_literal_double_dash()
    {
        var source = "SELECT 1;\r\n" + Group + "\r\nSELECT 2;";
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest();
        var result = formatter.Format(source, Enabled(), request);
        Assert.Equal(source.Replace(Group, Expected), result.Text);
        Assert.False(formatter.Format(result.Text, Enabled(), request).Changed);
        Assert.Equal(source, formatter.Format(source, FormattingOptions.Default, request).Text);
    }

    [Theory]
    [InlineData("-- Short\r\n/* Existing */", "/* Short */\r\n/* Existing */")]
    [InlineData("/* Existing */\r\n-- Short", "/* Existing */\r\n/* Short */")]
    [InlineData("-- First\r\nGO\r\n-- Second\r\n-- Third", "-- First\r\nGO\r\n-- Second\r\n-- Third")]
    public void Keeps_existing_blocks_and_batch_boundaries(string group, string expected)
    {
        var source = "SELECT 1;\r\n" + group + "\r\nSELECT 2;";
        var result = new ScriptDomSqlFormatter().Format(source, Enabled(), new FormatRequest());
        Assert.Equal(source.Replace(group, expected), result.Text);
    }

    [Theory]
    [InlineData("-- SQL Prompt formatting off")]
    [InlineData("--#region Test")]
    [InlineData("-- :setvar env test")]
    [InlineData("--+ optimizer hint")]
    [InlineData("-- embedded /* text")]
    [InlineData("-- embedded */ text")]
    [InlineData("--")]
    public void Leaves_the_whole_run_with_special_content(string comment)
    {
        var source = "SELECT 1;\r\n" + Group.Replace("-- Second", comment) + "\r\nSELECT 2;";
        var result = SettingsPreview.Format(source, Enabled());
        Assert.Equal(source, result.Result!.Text);
        Assert.Contains(result.Diagnostics, d => d.Code == "TSF3112");
    }

    [Fact]
    public void Special_asterisk_treatment_requires_a_projection_and_explicit_opt_in()
    {
        const string sql = "SELECT 1;\r\n/* Existing */\r\n-- , p.price, p.*\r\nSELECT 2;";
        var skipped = SettingsPreview.Format(sql, Enabled());
        Assert.Equal(sql, skipped.Result!.Text);
        Assert.Contains(skipped.Diagnostics, d => d.Code == "TSF3113");
        var formatter = new ScriptDomSqlFormatter();
        Assert.Contains("/* `, p.price, p.*` */", formatter.Format(sql, Enabled(quote: true), new FormatRequest()).Text);
        var prose = sql.Replace(", p.price, p.*", "Item heading *");
        Assert.Equal(prose, formatter.Format(prose, Enabled(quote: true), new FormatRequest()).Text);
    }

    [Fact]
    public void Selection_can_rewrite_a_complete_run_without_reaching_nearby_comments()
    {
        const string head = "SELECT 1;\r\n";
        const string tail = "\r\nSELECT 2;";
        const string source = head + Group + tail;
        var editor = new EditorSqlFormatter();
        var fullRun = new SqlTextSpan(head.Length, Group.Length);
        Assert.Equal(head + Expected + tail, editor.Format(source, Enabled(), fullRun).Text);
        Assert.Equal(head + Expected + tail, new ScriptDomSqlFormatter().Format(source, Enabled(),
            new FormatRequest(FormatScope.Selection, fullRun, dialect: SqlDialectVersion.Sql2019)).Text);
        Assert.Equal(source, editor.Format(source, Enabled(), new SqlTextSpan(head.Length, Group.IndexOf("\r\n", StringComparison.Ordinal))).Text);
        var off = "-- SQL Prompt formatting off\r\n" + source + "\r\n-- SQL Prompt formatting on";
        Assert.Equal(off, editor.Format(off, Enabled(), new SqlTextSpan(off.IndexOf(Group, StringComparison.Ordinal), Group.Length)).Text);
    }

    [Fact]
    public void Settings_round_trip_and_show_both_examples()
    {
        var settings = new SettingsEditorModel();
        var field = settings.Fields.Single(f => f.RuleKey == Combine);
        var quoteField = settings.Fields.Single(f => f.RuleKey == Quote);
        Assert.False((bool)settings.Get(field.Id));
        Assert.False((bool)settings.Get(quoteField.Id));
        settings.Set(field.Id, true);
        settings.Set(quoteField.Id, true);
        var json = settings.Export();
        settings.ResetAll();
        settings.Import(json);
        foreach (var ru in new[] { false, true })
        {
            var ui = new SettingsPresentation(ru);
            Assert.Equal("global.basics", ui.PageId(field));
            Assert.Contains("/*", SettingsPreview.Format(ui.FieldExample(field)!, settings.Options).Result!.Text);
            Assert.Contains("/* `, p.price, p.*` */",
                SettingsPreview.Format(ui.FieldExample(quoteField)!, settings.Options).Result!.Text);
        }
    }
}
