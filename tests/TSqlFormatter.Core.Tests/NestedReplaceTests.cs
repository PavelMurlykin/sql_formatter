using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class NestedReplaceTests
{
    private const string Key = "layout.nestedReplace";
    private const string Off = "-- SQL Prompt formatting off";
    private const string On = "-- SQL Prompt formatting on";
    private const string Newline = "\r\n";
    private static FormattingOptions ProfileA => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));
    private const SqlDialectVersion Dialect = SqlDialectVersion.Sql2019;
    private static readonly FormatRequest Request = new(dialect: Dialect);

    [LocalProfilesFact]
    public void Fits_a_deep_chain_with_collations_and_preserves_every_original_token()
    {
        var source = Function(66);
        var formatter = new ScriptDomSqlFormatter();
        var formatted = formatter.Format(source, ProfileA, Request);
        Assert.True(formatted.Changed);
        Assert.Empty(formatted.Diagnostics);
        Assert.All(formatted.Text.Split('\n'), line => Assert.True(line.TrimEnd('\r').Length <= 160));
        var openings = formatted.Text.Split('\n').Where(line => line.Trim() == "REPLACE(").ToArray();
        Assert.Equal(66, openings.Length);
        Assert.All(openings.Zip(openings.Skip(1)), pair =>
            Assert.Equal(1, pair.Second.Length - pair.First.Length));
        Assert.Equal(Tokens(source), Tokens(formatted.Text));
        Assert.False(formatter.Format(formatted.Text, ProfileA, Request).Changed);
    }

    [LocalProfilesFact]
    public void Formats_only_the_chosen_pair_and_inserts_one_return_terminator()
    {
        const string other = Off + "\r\nSELECT    1;\r\n" + On + "\r\nGO\r\n";
        var source = other + Function(66, protect: true);
        var span = Region(source, other.Length);
        var formatted = ProtectedReplaceFormatter.Preview(source, span, ProfileA, Dialect);
        Assert.True(formatted.Changed);
        Assert.Empty(formatted.Diagnostics);
        var edit = Assert.Single(formatted.Edits);
        Assert.True(edit.Span.StartOffset > span.StartOffset && edit.Span.EndOffset < span.EndOffset);
        Assert.StartsWith(other, formatted.Text);
        Assert.EndsWith(";" + Newline + "        " + On + Newline + "END;" + Newline + "GO" + Newline, formatted.Text);
        var lastClose = source.LastIndexOf(')') + 1;
        Assert.Equal(Tokens(source.Insert(lastClose, ";")), Tokens(formatted.Text));
        var next = ProtectedReplaceFormatter.Preview(formatted.Text, Region(formatted.Text, other.Length), ProfileA, Dialect);
        Assert.Empty(next.Diagnostics);
        Assert.False(next.Changed);
        var ordinary = new ScriptDomSqlFormatter().Format(formatted.Text, ProfileA, Request);
        var editedRegion = Region(formatted.Text, other.Length);
        var ordinaryRegion = Region(ordinary.Text, ordinary.Text.LastIndexOf(Off, StringComparison.Ordinal));
        Assert.Equal(formatted.Text.Substring(editedRegion.StartOffset, editedRegion.Length),
            ordinary.Text.Substring(ordinaryRegion.StartOffset, ordinaryRegion.Length));
    }

    [LocalProfilesFact]
    public void Plain_formatting_preserves_the_original_region_and_the_result_stays_stable_after_removing_the_pair()
    {
        var source = Function(66, protect: true);
        var formatter = new ScriptDomSqlFormatter();
        var span = Region(source);
        Assert.False(formatter.Format(source, ProfileA, Request).Changed);
        Assert.False(new EditorSqlFormatter().Format(source, ProfileA, new SqlTextSpan(span.StartOffset + Off.Length, span.Length - Off.Length - On.Length)).Changed);
        var edited = ProtectedReplaceFormatter.Preview(source, span, ProfileA, Dialect);
        var withoutMarkers = string.Join(Newline, edited.Text.Split(new[] { Newline }, StringSplitOptions.None)
            .Where(s => s.Trim() != Off && s.Trim() != On));
        Assert.False(formatter.Format(withoutMarkers, ProfileA, Request).Changed);
    }

    [LocalProfilesTheory]
    [InlineData("partial", "TSF3130")]
    [InlineData("unclosed", "TSF3130")]
    [InlineData("nested", "TSF3130")]
    [InlineData("adjacent", "TSF3130")]
    [InlineData("comment", "TSF3132")]
    [InlineData("qualified", "TSF3132")]
    [InlineData("disabled", "TSF3131")]
    [InlineData("tooNarrow", "TSF3133")]
    public void Rejects_unsafe_or_unsupported_selections(string shape, string diagnostic)
    {
        var options = ProfileA;
        var source = Function(66, protect: true);
        var span = Region(source);
        switch (shape)
        {
            case "partial": span = new SqlTextSpan(span.StartOffset + Off.Length, span.Length - Off.Length); break;
            case "unclosed":
                source = source.Replace(On, "-- missing directive");
                span = new SqlTextSpan(span.StartOffset, source.IndexOf(Newline + "END;", StringComparison.Ordinal) - span.StartOffset);
                break;
            case "nested":
                source = Off + Newline + source + On;
                span = Region(source, Off.Length + Newline.Length);
                break;
            case "adjacent":
                source += Off + Newline + "SELECT 1;" + Newline + On;
                span = new SqlTextSpan(span.StartOffset, source.Length - span.StartOffset);
                break;
            case "comment": source = source.Replace("@input COLLATE", "@input /* source */ COLLATE"); span = Region(source); break;
            case "qualified": source = source.Replace("REPLACE(", "dbo.REPLACE("); span = Region(source); break;
            case "disabled": options = options.With(rules: options.Rules.With(Key, RuleValue.FromChoice("inherit"))); break;
            case "tooNarrow": options = options.With(general: new GeneralOptions(65, DocLineEnding.CrLf, true)); break;
        }
        var result = ProtectedReplaceFormatter.Preview(source, span, options, Dialect);
        Assert.Equal(diagnostic, Assert.Single(result.Diagnostics).Code);
        Assert.False(result.Changed);
        Assert.Equal(source, result.Text);
    }

    [Fact]
    public void Settings_preview_uses_the_same_profile_option()
    {
        var model = new SettingsEditorModel();
        var field = model.Fields.Single(x => x.RuleKey == Key);
        Assert.Equal("inherit", model.Get(field.Id));
        model.Set(field.Id, "fitWidth");
        var exported = model.Export();
        model.ResetAll();
        model.Import(exported);
        var presentation = new SettingsPresentation();
        var preview = SettingsPreview.Format(presentation.FieldExample(field)!, model.Options);
        Assert.Empty(preview.Diagnostics);
        Assert.Contains("REPLACE(" + Newline, preview.Result!.Text.ReplaceLineEndings(Newline));
    }

    private static string Function(int depth, bool protect = false) =>
        "CREATE FUNCTION dbo.f_prices (@input NVARCHAR(100))" + Newline
        + "RETURNS NVARCHAR(100)" + Newline + "AS" + Newline + "BEGIN" + Newline + "    RETURN" + Newline
        + (protect ? "        " + Off + Newline : "")
        + "        " + string.Concat(Enumerable.Repeat("REPLACE(", depth)) + "@input"
        + string.Concat(Enumerable.Range(0, depth).Select(i => $" COLLATE Cyrillic_General_CS_AS, N'а', N'{i}')"))
        + (protect ? Newline + "        " + On : ";") + Newline + "END;" + Newline + "GO" + Newline;

    private static SqlTextSpan Region(string text, int startAt = 0)
    {
        int start = text.IndexOf(Off, startAt, StringComparison.Ordinal);
        return new SqlTextSpan(start, text.IndexOf(On, start, StringComparison.Ordinal) + On.Length - start);
    }

    private static (TSqlTokenType, string)[] Tokens(string text)
    {
        var parsed = new ScriptDomSqlParser().Parse(text, Dialect);
        Assert.True(parsed.ParseSucceeded);
        return parsed.Tokens.Where(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile))
            .Select(t => (t.TokenType, t.Text)).ToArray();
    }
}
