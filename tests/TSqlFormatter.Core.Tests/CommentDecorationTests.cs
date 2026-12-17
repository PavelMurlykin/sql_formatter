using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class CommentDecorationTests
{
    private const string Key = "layout.normalizeCommentDecorations";
    private static FormattingOptions Enabled => FormattingOptions.Default.With(
        rules: FormattingOptions.Default.Rules.With(Key, RuleValue.FromBoolean(true)));

    [Theory]
    [InlineData("-- -------", "-- =======")]
    [InlineData("-----------", "-- ========")]
    [InlineData("---- Keep  this", "-- Keep  this")]
    [InlineData("--- Chapter ---", "-- Chapter")]
    [InlineData("/*\r\n** Price history\r\n** Last reviewed in April\r\n\r\n    Keep the archived prices.\r\n*/",
        "/*\r\nPrice history\r\nLast reviewed in April\r\n\r\n    Keep the archived prices.\r\n*/")]
    [InlineData("/*\r\n * 0 = Missing item\r\n * 1 = Active item\r\n * 2 = Archived item\r\n*/",
        "/*\r\n 0 = Missing item\r\n 1 = Active item\r\n 2 = Archived item\r\n*/")]
    public void Normalizes_only_recognized_decoration(string input, string expected)
    {
        var source = input + "\r\nSELECT 1;";
        var request = new FormatRequest(dialect: SqlDialectVersion.Sql2019);
        var formatter = new ScriptDomSqlFormatter();
        Assert.False(formatter.Format(source, FormattingOptions.Default, request).Changed);
        var formatted = formatter.Format(source, Enabled, request);
        Assert.Equal(expected + "\r\nSELECT 1;", formatted.Text);
        Assert.False(formatter.Format(formatted.Text, Enabled, request).Changed);
    }

    [Theory]
    [InlineData("-- -")]
    [InlineData("-- --")]
    [InlineData("-- :setvar Environment production")]
    [InlineData("--- SQL Prompt formatting off")]
    [InlineData("--- SELECT * ---")]
    [InlineData("/*\r\n * List item with details\r\n * Another item\r\n*/")]
    [InlineData("/**\r\n * @param seed\r\n */")]
    [InlineData("/*\r\n** Detail about rates\r\n/* nested block */\r\n*/")]
    [InlineData("/*\r\n** SELECT price\r\n * quantity\r\n*/")]
    [InlineData("/*\r\n** Price multiplied by tax * quantity\r\n*/")]
    [InlineData("/*\r\n** :setvar Rate zero\r\n*/")]
    [InlineData("/*\r\n** File mask orders_*.sql\r\n*/")]
    public void Leaves_code_directives_and_ambiguous_decoration_untouched(string comment)
    {
        var source = comment + "\r\nSELECT N'--- a --- /* ** */';";
        Assert.Equal(source, new ScriptDomSqlFormatter().Format(source, Enabled, new FormatRequest()).Text);
    }

    [Fact]
    public void Preserves_inline_subtraction_and_does_not_make_another_group_warning()
    {
        const string input = "SELECT amount -- - discount\r\nFROM dbo.prices;";
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest();
        var text = formatter.Format(input, Enabled, request).Text;
        Assert.Equal("SELECT amount /* - discount */\r\nFROM dbo.prices;", text);
        Assert.False(formatter.Format(text, Enabled, request).Changed);
        const string withNeighbor = "SELECT amount -- - discount\r\n-- Detail about discount\r\nFROM dbo.prices;";
        Assert.Equal(withNeighbor, formatter.Format(withNeighbor, Enabled, request).Text);
    }

    [Fact]
    public void Selection_respects_token_boundaries_and_SQL_Prompt_regions()
    {
        const string ruler = "---------";
        var input = ruler + "\r\nSELECT 1;\r\nGO\r\n" + ruler + "\r\nSELECT 2;";
        var start = input.LastIndexOf(ruler, StringComparison.Ordinal);
        var editor = new EditorSqlFormatter();
        var options = Enabled.With(rules: Enabled.Rules.With("layout.normalizeCommentWhitespace", RuleValue.FromBoolean(true)));
        Assert.Equal(input.Substring(0, start) + "-- ======\r\nSELECT 2;",
            editor.Format(input, options, new SqlTextSpan(start, ruler.Length)).Text);
        Assert.Equal(input, editor.Format(input, Enabled, new SqlTextSpan(start, ruler.Length - 1)).Text);
        var protectedText = "-- SQL Prompt formatting off\r\n" + input + "\r\n-- SQL Prompt formatting on";
        Assert.Equal(protectedText, editor.Format(protectedText, Enabled,
            new SqlTextSpan(protectedText.LastIndexOf(ruler, StringComparison.Ordinal), ruler.Length)).Text);
    }

    [Fact]
    public void Applies_group_and_divider_edits_in_source_order()
    {
        const string input = "-- -------\r\nSELECT 1;\r\n-- First\r\n-- Second\r\n-- Third\r\nSELECT 2;";
        var options = Enabled.With(rules: Enabled.Rules.With("layout.combineCommentGroups", RuleValue.FromBoolean(true)));
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest();
        var result = formatter.Format(input, options, request);
        Assert.StartsWith("-- =======", result.Text);
        Assert.Contains("/*\r\n    First\r\n    Second\r\n    Third\r\n*/", result.Text);
        Assert.False(formatter.Format(result.Text, options, request).Changed);
    }

    [Fact]
    public void Settings_preview_uses_the_same_option_as_the_formatter()
    {
        var settings = new SettingsEditorModel();
        var field = settings.Fields.Single(x => x.RuleKey == Key);
        Assert.False((bool)settings.Get(field.Id));
        settings.Set(field.Id, true);
        foreach (var russian in new[] { false, true })
        {
            var ui = new SettingsPresentation(russian);
            Assert.Equal("global.basics", ui.PageId(field));
            var preview = SettingsPreview.Format(ui.FieldExample(field)!, settings.Options);
            Assert.Contains("-- =======", preview.Result!.Text);
            Assert.Contains("Details about item prices", preview.Result.Text);
            Assert.DoesNotContain("** Details", preview.Result.Text);
        }
        var ambiguous = SettingsPreview.Format("-- -\nSELECT 1;", settings.Options);
        Assert.Contains(ambiguous.Diagnostics, x => x.Code == "TSF3121");
    }
}
