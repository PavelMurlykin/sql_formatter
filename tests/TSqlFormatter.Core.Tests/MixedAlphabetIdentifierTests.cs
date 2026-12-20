using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Formatting.Builders;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class MixedAlphabetIdentifierTests
{
    private const string Column = "PriceSpe\u0441ial";
    private const string Constraint = "DF_price_Spe\u0441ial";
    private const string Index = "IX_price_i\u0445";
    private const SqlDialectVersion Dialect = SqlDialectVersion.Sql2019;
    private static FormattingOptions ProfileA => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    [LocalProfilesTheory]
    [InlineData("[", "]", QuoteType.SquareBracket)]
    [InlineData("", "", QuoteType.NotQuoted)]
    [InlineData("\"", "\"", QuoteType.DoubleQuote)]
    public void Formatting_preserves_name_code_points_case_and_existing_delimiters(
        string open, string close, QuoteType quoteType)
    {
        var options = ProfileA;
        Assert.True(options.Rules.Get("syntax.removeOptionalBrackets").Boolean);
        var input = Sample(open, close);
        var formatter = new ScriptDomSqlFormatter();
        var request = new FormatRequest(dialect: Dialect);
        var formatted = formatter.Format(input, options, request);
        Assert.True(formatted.ParseSucceeded);
        Assert.Empty(formatted.Diagnostics);
        Assert.DoesNotContain("[price_id]", formatted.Text);

        var parsed = new ScriptDomSqlParser().Parse(formatted.Text, Dialect);
        Assert.True(parsed.ParseSucceeded);
        var all = new SqlFragmentWalker().Walk(parsed.Root!).OfType<Identifier>().ToArray();
        Assert.Contains(all, i => i.Value == "price_id" && i.QuoteType == QuoteType.NotQuoted);
        var identifiers = all
            .Where(i => i.Value.Any(c => c is '\u0441' or '\u0445')).OrderBy(i => i.StartOffset).ToArray();
        Assert.Equal(new[] { Column, Constraint, Index, Column }, identifiers.Select(i => i.Value));
        Assert.All(identifiers, i => Assert.Equal(quoteType, i.QuoteType));
        Assert.Equal(identifiers.Select(i => open + i.Value + close),
            identifiers.Select(i => formatted.Text.Substring(i.StartOffset, i.FragmentLength)));
        Assert.False(formatter.Format(formatted.Text, options, request).Changed);
    }

    [LocalProfilesTheory]
    [InlineData(Column, "PriceSpecial")]
    [InlineData(Constraint, "DF_price_Special")]
    [InlineData(Index, "IX_price_ix")]
    [InlineData(Column, "pricespe\u0441ial")]
    public void Token_validation_rejects_lookalike_substitutions_and_case_changes(string original, string replacement)
    {
        var options = ProfileA;
        var parser = new ScriptDomSqlParser();
        var input = Sample("[", "]");
        var before = parser.Parse(input, Dialect);
        var formatter = new ScriptDomSqlFormatter();
        var formatted = formatter.Format(input, options, new FormatRequest(dialect: Dialect));
        Assert.Contains(original, formatted.Text);
        Assert.True(SqlTokenSafety.PreservesTokens(before, parser.Parse(formatted.Text, Dialect), options));

        var changed = parser.Parse(formatted.Text.Replace(original, replacement, StringComparison.Ordinal), Dialect);
        Assert.True(changed.ParseSucceeded);
        Assert.False(SqlTokenSafety.PreservesTokens(before, changed, options));
    }

    private static string Sample(string open, string close)
    {
        string Quote(string value) => open + value + close;
        return "CREATE TABLE dbo.stage_price ([price_id] INT NOT NULL, "
            + Quote(Column) + " INT CONSTRAINT " + Quote(Constraint) + " DEFAULT 0 NOT NULL);\r\n"
            + "CREATE NONCLUSTERED INDEX " + Quote(Index) + " ON dbo.stage_price (" + Quote(Column) + ");\r\nGO\r\n";
    }
}
