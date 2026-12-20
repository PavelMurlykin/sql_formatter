using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed partial class ProfileASyntaxTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    private static SqlParseResult Parse(string sql) =>
        new ScriptDomSqlParser().Parse(sql, SqlDialectVersion.Sql2019);

    private static string Format(string sql, FormattingOptions? options = null)
    {
        options ??= Profile;
        var formatter = new ScriptDomSqlFormatter();
        var request = FormatRequest.ForFile("test.sql", SqlDialectVersion.Sql2019);
        var first = formatter.Format(sql, options, request);
        Assert.True(first.ParseSucceeded);
        Assert.Empty(first.Diagnostics);
        var second = formatter.Format(first.Text, options, request);
        Assert.Empty(second.Diagnostics);
        Assert.False(second.Changed);
        return first.Text;
    }

    [LocalProfilesTheory]
    [InlineData("explicitAliases")]
    [InlineData("expressionAliases")]
    [InlineData("keywordSpelling")]
    [InlineData("standardComparisons")]
    [InlineData("twoWordJoins")]
    [InlineData("explicitTransactions")]
    [InlineData("parenthesizeTop")]
    [InlineData("explicitTableHints")]
    [InlineData("simplifyGrouping")]
    [InlineData("canonicalTypes")]
    [InlineData("omitDeclarationAs")]
    [InlineData("omitParameterParentheses")]
    [InlineData("collapseEmptyBatches")]
    [InlineData("explicitSortDirections")]
    [InlineData("wrapModuleBodies", "ProfileABlocks")]
    [InlineData("wrapIfBranches", "ProfileABlocks")]
    [InlineData("wrapWhileBodies", "ProfileABlocks")]
    [InlineData("flattenElseIf", "ProfileABlocks")]
    [InlineData("separateThrow", "ProfileABlocks")]
    public void Each_opt_in_has_a_sql150_pair_and_independent_profile_control(string name, string suite = "ProfileASyntax")
    {
        string Read(string dir) => File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, suite, dir, "dbo." + name + ".sql"));
        var source = Read("input");
        var expected = Read("expected");
        var key = "syntax." + name;
        var profile = Profile;
        Assert.False(FormattingOptions.Default.Rules.Get(key).Boolean);
        Assert.True(profile.Rules.Get(key).Boolean);
        var disabled = profile.With(rules: profile.Rules.With(key, RuleValue.FromBoolean(false)));
        Assert.NotEqual(expected, Format(source, disabled));
        Assert.Equal(expected, Format(source, profile));
        var before = Parse(source);
        var after = Parse(expected);
        Assert.True(before.ParseSucceeded && after.ParseSucceeded);
        Assert.True(SqlTokenSafety.PreservesTokens(before, after, profile));
        Assert.False(SqlTokenSafety.PreservesTokens(before, after, disabled));

        var serializer = new SqlFormatterConfigurationSerializer();
        Assert.True(serializer.Parse("{\"version\":2}", profile).Options!.Rules.Get(key).Boolean);
        var imported = new SettingsEditorModel();
        imported.Import(new SettingsEditorModel(profile).Export());
        Assert.True(imported.Options.Rules.Get(key).Boolean);
        var field = imported.Fields.Single(f => f.RuleKey == key);
        foreach (var ru in new[] { true, false })
        {
            var ui = new SettingsPresentation(ru);
            Assert.Equal("global.basics", ui.PageId(field));
            Assert.NotEmpty(ui.Title(field));
            var sample = ui.FieldExample(field);
            Assert.NotNull(sample);
            var active = SettingsPreview.Format(sample, imported.Options);
            var inactive = SettingsPreview.Format(sample, disabled);
            Assert.Empty(active.Diagnostics);
            Assert.Empty(inactive.Diagnostics);
            Assert.NotEqual(active.Result!.Text, inactive.Result!.Text);
        }
    }

    [LocalProfilesFact]
    public void Moves_only_column_aliases_and_keeps_variable_assignments_comments_and_literal_text()
    {
        var text = Format("SELECT @x = @y + 1;\r\nSELECT label = a.id, n = (a.qty + 1) * 2, "
            + "keep /* boundary */ = 3, a.qty   q FROM dbo.items    a;\r\n"
            + "EXEC(N'SELECT label = a.id FROM dbo.items a');");
        Assert.Contains("@x = @y + 1", text);
        Assert.Contains("a.id AS label", text);
        Assert.Contains("(a.qty + 1) * 2 AS n", text);
        Assert.Contains("keep /* boundary */ = 3", text);
        Assert.Contains("a.qty AS q", text);
        Assert.Contains("dbo.items AS a", text);
        Assert.Contains("N'SELECT label = a.id FROM dbo.items a'", text);
    }

    [LocalProfilesFact]
    public void Dates_names_outputs_and_transactions_are_specific_to_their_roles()
    {
        var text = Format("BEGIN TRAN tx; EXECUTE dbo.p @id = @id OUT; ROLLBACK TRAN tx; COMMIT WORK;\r\n"
            + "SELECT DATEDIFF(ms, @d, @e), DATEPART(y, @d), dbo.DATEADD(dd, 1, @d), "
            + "dbo.other('dd'), d.dd FROM dbo.d AS d;\r\n"
            + "CREATE TABLE #t (v dbo.custom_type);");
        foreach (var value in new[] { "BEGIN TRANSACTION tx", "EXEC dbo.p", "@id = @id OUTPUT",
            "ROLLBACK TRANSACTION tx", "COMMIT WORK", "DATEDIFF(MILLISECOND,", "DATEPART(DAYOFYEAR,",
            "dbo.DATEADD(dd,", "dbo.other('dd')", "d.dd", "dbo.custom_type" })
            Assert.Contains(value, text);
    }

    [LocalProfilesFact]
    public void Keeps_function_parameters_and_hints_and_never_joins_an_outer_condition_to_where()
    {
        var text = Format("CREATE FUNCTION dbo.f(@id INT) RETURNS INT AS BEGIN IF @id != 0 RETURN 1; RETURN 0; END;\r\nGO\r\n"
            + "SELECT TOP 1 a.id FROM dbo.a a (NOLOCK) LEFT OUTER JOIN dbo.b b WITH (UPDLOCK, ROWLOCK) "
            + "ON (a.id = b.id OR b.id = 2) WHERE a.id != 4;");
        Assert.Matches(@"dbo\.f\s*\(\s*@id INT\s*\)", text);
        Assert.Contains("@id <> 0", text);
        Assert.Contains("a WITH (NOLOCK)", text);
        Assert.Contains("LEFT JOIN", text);
        Assert.Contains("b WITH (UPDLOCK, ROWLOCK)", text);
        Assert.Contains("OR b.id = 2", text);
        Assert.Contains("WHERE a.id <> 4", text);
    }

    [LocalProfilesTheory]
    [InlineData("b.id AS key_b", "b.id AS key_a")]
    [InlineData("a.id AS key_a, b.id AS key_b", "b.id AS key_b, a.id AS key_a")]
    [InlineData("LEFT JOIN", "INNER JOIN")]
    [InlineData("a.id = b.id", "a.id = b.other_id")]
    [InlineData("a.id <> 2", "a.id = 2")]
    [InlineData("WITH (NOLOCK)", "WITH (UPDLOCK)")]
    [InlineData("TOP (3)", "TOP (4)")]
    [InlineData("DATEADD(DAY, 1", "DATEADD(MONTH, 1")]
    [InlineData("ROLLBACK TRANSACTION tx", "ROLLBACK TRANSACTION ty")]
    public void Rejects_valid_but_different_trees(string original, string replacement)
    {
        const string input = "SELECT TOP 3 key_a = a.id, b.id key_b, DATEADD(dd, 1, a.dt) AS due "
            + "FROM dbo.a a (NOLOCK) LEFT OUTER JOIN dbo.b b ON a.id = b.id WHERE a.id != 2; ROLLBACK TRAN tx;";
        const string output = "SELECT TOP (3) a.id AS key_a, b.id AS key_b, DATEADD(DAY, 1, a.dt) AS due "
            + "FROM dbo.a AS a WITH (NOLOCK) LEFT JOIN dbo.b AS b ON a.id = b.id WHERE a.id <> 2; ROLLBACK TRANSACTION tx;";
        var before = Parse(input);
        Assert.True(SqlTokenSafety.PreservesTokens(before, Parse(output), Profile));
        var tampered = Parse(output.Replace(original, replacement));
        Assert.True(tampered.ParseSucceeded);
        Assert.False(SqlTokenSafety.PreservesTokens(before, tampered, Profile));
    }

    [LocalProfilesFact]
    public void Sort_directions_keep_default_ascending_and_never_switch_descending()
    {
        const string input = "SELECT id FROM dbo.items ORDER BY status_code, id DESC;";
        var text = Format(input);
        Assert.Contains("status_code ASC", text);
        Assert.Contains("id DESC", text);
        Assert.DoesNotContain("ASC", Format("SELECT id FROM dbo.items ORDER BY id;"));
        var changed = text.Replace("status_code ASC", "status_code DESC");
        Assert.False(SqlTokenSafety.PreservesTokens(Parse(input + "\r\nGO\r\n"), Parse(changed), Profile));
    }

    [LocalProfilesFact]
    public void Skips_directives_repeat_counts_and_unselected_text()
    {
        const string off = "-- SQL Prompt formatting off\r\nSELECT TOP 1 f.id x FROM dbo.foo f (NOLOCK);\r\n-- SQL Prompt formatting on";
        Assert.Contains(off, Format(off + "\r\nSELECT TOP 2 a.id a_id FROM dbo.a a;"));
        const string batch = "SELECT 1;\r\nGO 2\r\nGO\r\nSELECT 3;\r\n";
        var formatter = new ScriptDomSqlFormatter();
        Assert.Equal(batch, formatter.Format(batch, Profile,
            new FormatRequest(dialect: SqlDialectVersion.Sql2019)).Text);

        const string prefix = "SELECT t.id x FROM dbo.items t WHERE ";
        const string filter = "t.id != 1";
        const string suffix = " AND t.id != 2;";
        var result = new EditorSqlFormatter().Format(prefix + filter + suffix, Profile,
            new SqlTextSpan(prefix.Length, filter.Length));
        Assert.Equal(prefix + "t.id <> 1" + suffix, result.Text);
    }
}
