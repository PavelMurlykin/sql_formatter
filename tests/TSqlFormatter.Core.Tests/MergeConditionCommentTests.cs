using Newtonsoft.Json;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class MergeConditionCommentTests
{
    private const string Key = "layout.mergeConditionComments";
    private const string Short = "WHEN MATCHED -- Existing item\r\n    AND";
    private const string Joined = "WHEN MATCHED /* Existing item */ AND";
    private const string Sql = "MERGE dbo.prices AS trg USING dbo.changes AS src ON trg.id = src.id\r\n"
        + Short + " -- Price changed\r\n    trg.price <> src.price THEN UPDATE SET price = src.price;";
    private static FormattingOptions ProfileA => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    private static FormattingOptions Enable(FormattingOptions options) =>
        options.With(rules: options.Rules.With(Key, RuleValue.FromChoice("inlineBlock")));

    private static string Format(string sql, FormattingOptions profile)
    {
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest(dialect: SqlDialectVersion.Sql2019);
        var first = formatter.Format(sql, profile, request);
        Assert.True(first.ParseSucceeded);
        Assert.Empty(first.Diagnostics);
        var second = formatter.Format(first.Text, profile, request);
        Assert.Empty(second.Diagnostics);
        Assert.False(second.Changed);
        Assert.Equal(first.Text, second.Text);
        return first.Text;
    }

    [LocalProfilesFact]
    public void Changes_only_the_first_comment_and_its_gaps_in_each_batch()
    {
        string input = Sql + "\r\nGO\r\n" + Sql.Replace("Existing item", "Уже  есть");
        var expected = input.Replace(Short, Joined).Replace(Short.Replace("Existing item", "Уже  есть"),
            Joined.Replace("Existing item", "Уже  есть"));
        Assert.Equal(expected, Format(input, Enable(FormattingOptions.Default)));
        var disabled = ProfileA.With(rules: ProfileA.Rules.With(Key, RuleValue.FromChoice("preserve")));
        Assert.Contains(Short, Format(Sql, disabled));
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileAComments", "dbo.merge_price.sql"));
        Assert.Contains(Joined + " -- Price changed\r\n", Format(fixture, ProfileA));
    }

    [Theory]
    [InlineData("-- SQL Prompt formatting off")]
    [InlineData("--#region merge")]
    [InlineData("-- :setvar var value")]
    [InlineData("--! directive")]
    [InlineData("--+ hint")]
    [InlineData("-- nested /* block */")]
    [InlineData("-- stray */ tail")]
    [InlineData("-- open /*")]
    [InlineData("--")]
    [InlineData("-- comment\r\n    -- details")]
    [InlineData("/* already a block */ -- details")]
    public void Leaves_unsafe_or_ambiguous_groups_untouched(string comment)
    {
        var input = Sql.Replace("-- Existing item", comment);
        Assert.Equal(input, Format(input, Enable(FormattingOptions.Default)));
    }

    [Fact]
    public void Respects_width_including_the_second_comment_and_ignores_literals()
    {
        var options = Enable(FormattingOptions.Default);
        var longTail = Sql.Replace("Price changed", new string('a', options.General.MaxLineWidth));
        Assert.Equal(longTail, Format(longTail, options));
        var quoted = "SELECT N'WHEN MATCHED -- Example AND' AS note;";
        Assert.Equal(quoted, Format(quoted, options));
        var other = Sql.Replace(Short, "WHEN MATCHED AND trg.id > 0 -- Existing item\r\n    AND");
        Assert.Equal(other, Format(other, options));
    }

    [LocalProfilesFact]
    public void Leaves_not_matched_and_protected_prefixes_intact()
    {
        const string insert = "MERGE dbo.prices AS trg USING dbo.changes AS src ON trg.id = src.id\r\n"
            + "WHEN NOT MATCHED -- New item\r\nAND src.price > 0 THEN INSERT (id, price) VALUES (src.id, src.price);";
        Assert.Equal(insert, Format(insert, Enable(FormattingOptions.Default)));
        var input = Sql.Replace("-- Existing item", "--+keep_hint");
        Assert.Contains("MATCHED --+keep_hint\r\n", Format(input, ProfileA));
        Assert.Contains(Short, Format(Sql, FormattingOptions.Default));
    }

    [Fact]
    public void Exact_width_boundary_counts_the_full_joined_line()
    {
        var options = Enable(FormattingOptions.Default);
        var width = (Joined + " -- Price changed").Length;
        var exact = options.With(general: new GeneralOptions(width, DocLineEnding.CrLf, false));
        var overflow = options.With(general: new GeneralOptions(width - 1, DocLineEnding.CrLf, false));
        Assert.Contains(Joined, Format(Sql, exact));
        Assert.Contains(Short, Format(Sql, overflow));
        Assert.Contains(SettingsPreview.Format(Sql, overflow).Diagnostics, d => d.Code == "TSF3104");
    }

    [LocalProfilesFact]
    public void Preserves_the_other_batch_and_the_rest_of_the_predicate_in_the_editor()
    {
        const string input = Sql + "\r\nGO\r\n" + Sql;
        var span = new SqlTextSpan(input.LastIndexOf(Short, StringComparison.Ordinal), Short.Length);
        var result = new EditorSqlFormatter().Format(input, ProfileA, span);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(Sql + "\r\nGO\r\n" + Sql.Replace(Short, Joined), result.Text);
    }

    [LocalProfilesFact]
    public void Only_exact_permitted_edits_survive_token_validation()
    {
        var parser = new ScriptDomSqlParser();
        var input = parser.Parse(Sql, SqlDialectVersion.Sql2019);
        foreach (var options in new[] { Enable(FormattingOptions.Default), ProfileA })
        {
            var result = Format(Sql, options);
            Assert.Contains(Joined, result);
            bool Valid(string text) => SqlTokenSafety.PreservesTokens(input, parser.Parse(text, SqlDialectVersion.Sql2019), options);
            Assert.True(Valid(result));
            Assert.False(Valid(result.Replace("Existing item", "different")));
            Assert.False(Valid(result.Replace(Joined, "WHEN MATCHED AND /* Existing item */")));
            Assert.False(Valid(result.Replace("-- Price changed", "-- Wrong")));
            Assert.False(Valid(result.Replace("<>", "=")));
        }
    }

    [LocalProfilesFact]
    public void Selection_must_contain_the_entire_header_and_respect_external_directives()
    {
        var formatter = new EditorSqlFormatter();
        var options = Enable(FormattingOptions.Default);
        var span = new SqlTextSpan(Sql.IndexOf(Short, StringComparison.Ordinal), Short.Length);
        Assert.Equal(Sql.Replace(Short, Joined), formatter.Format(Sql, options, span).Text);
        var incomplete = new SqlTextSpan(span.StartOffset, Short.IndexOf("\r\n", StringComparison.Ordinal));
        var skipped = formatter.Format(Sql, options, incomplete);
        Assert.Equal(Sql, skipped.Text);
        Assert.Contains(skipped.Diagnostics, d => d.Code == "TSF3105");
        Assert.Equal(Sql, new ScriptDomSqlFormatter().Format(Sql, options, new FormatRequest(FormatScope.Selection, incomplete)).Text);
        const string off = "-- SQL Prompt formatting off\r\n";
        var protectedSql = off + Sql + "\r\n-- SQL Prompt formatting on\r\n";
        Assert.Equal(protectedSql, Format(protectedSql, ProfileA));
        Assert.Equal(protectedSql, formatter.Format(protectedSql, ProfileA, new SqlTextSpan(off.Length, Sql.Length)).Text);
    }

    [Fact]
    public void Setting_round_trips_and_previews_explain_skips()
    {
        var model = new SettingsEditorModel();
        var field = model.Fields.Single(f => f.RuleKey == Key);
        Assert.Equal("preserve", model.Get(field.Id));
        model.Set(field.Id, "inlineBlock");
        var saved = model.Export();
        model.ResetAll();
        model.Import(saved);
        Assert.Equal("inlineBlock", model.Get(field.Id));
        foreach (bool ru in new[] { true, false })
        {
            var ui = new SettingsPresentation(ru);
            Assert.Equal("data.merge", ui.PageId(field));
            Assert.Contains("MATCHED", ui.Title(field));
            var sample = ui.FieldExample(field)!;
            var preview = SettingsPreview.Format(sample, model.Options);
            Assert.Empty(preview.Diagnostics);
            Assert.Contains("MATCHED /*", preview.Result!.Text);
        }
        var skip = SettingsPreview.Format(Sql.Replace("Existing item", "unsafe */ tail"), model.Options);
        Assert.Contains(skip.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Info);
        Assert.Throws<JsonSerializationException>(() => model.Import("""{"version":2,"rules":{"layout.mergeConditionComments":"always"}}"""));
    }
}
