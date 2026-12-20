using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class SqlPromptSyntaxRegressionTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    [LocalProfilesTheory]
    [InlineData("Schema.sql", "UQ_other", "dbo.trg_sample")] // NM0203, NM0961, NM0962, AM0291, RD0247, FL0308
    [InlineData("Expressions.sql", "UNION ALL", "VARCHAR(12)")] // CS0942, RD0706
    public void ProfileA_preserves_object_names_and_expression_contracts(string file, string first, string second)
    {
        var text = Format(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", file)));
        Assert.Contains(first, text);
        Assert.Contains(second, text);
    }

    [LocalProfilesFact]
    public void ProfileA_statement_boundaries_keep_both_branches_and_exact_identifier_spelling()
    {
        // FM0251, CV0201, NM0259 and CS0844. The "o" in the alias is Cyrillic.
        var text = Format(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Boundaries.sql")));
        Assert.Contains("WITH ids", text);
        Assert.Contains("i.item_id;\r\n\r\nWITH ids", text);
        Assert.Contains("[c\u043ede]", text);
        Assert.Equal(3, text.Split("[catch]", StringSplitOptions.None).Length - 1);
        Assert.Equal(2, text.Split("PRINT 'ok'", StringSplitOptions.None).Length - 1);
        Assert.Contains("-- keep this branch", text);
    }

    [LocalProfilesTheory]
    [InlineData("SELECT 1\n;WITH", "SELECT 1;\r\n\r\nWITH")]
    [InlineData("SELECT 1 -- explain\n;WITH", "SELECT 1; -- explain")]
    [InlineData("SELECT 1 /* note */\n;WITH", "SELECT 1; /* note */")]
    [InlineData(";WITH", "WITH")]
    [InlineData("SELECT 1;\nGO\n;WITH", "GO\r\n\r\nWITH")]
    [InlineData("SELECT 1;\n;WITH", "SELECT 1;\r\n\r\nWITH")]
    [InlineData("retry: ;WITH", "retry:")]
    [InlineData("IF @n = 0 SELECT 0 ELSE SELECT 1\n;WITH", "SELECT 1;")]
    [InlineData("BEGIN TRY SELECT 1 END TRY BEGIN CATCH THROW END CATCH\n;WITH", "END CATCH;")]
    public void Separators_belong_to_the_preceding_executable_statement(string prefix, string expected)
    {
        var text = Format(prefix + " ids AS (SELECT 2 AS id) SELECT id FROM ids;");
        Assert.Contains(expected, text);
        Assert.DoesNotContain(";WITH", text);
        Assert.DoesNotContain("retry:;", text);
        Assert.DoesNotContain(";;", text);
        Assert.DoesNotContain(text.Split('\n'), line => line.Trim() == ";");
        Assert.Contains("WITH ids", text);
    }

    [LocalProfilesTheory]
    [InlineData("PRINT 'a'/* first */; -- second\nSELECT 2;")]
    [InlineData("PRINT 'a' -- first\n; /* second */ SELECT 2;")]
    [InlineData("/* first */; -- second\nSELECT 2;")]
    public void Semicolon_keeps_independent_comment_groups_apart(string source)
    {
        var text = Format(source);
        var first = text.IndexOf("first", StringComparison.Ordinal);
        var second = text.IndexOf("second", StringComparison.Ordinal);
        Assert.True(first >= 0 && second > first);
        Assert.Contains(";", text[first..second]);
        Assert.Equal(text, Format(text));
    }

    [LocalProfilesTheory]
    [InlineData("BEGIN ;SELECT 1 END;", "SELECT 1;")]
    [InlineData("BEGIN;\n;THROW 50000, 'stop', 1; END;", "BEGIN;\r\n    THROW 50000")]
    [InlineData("BEGIN\n;THROW 50000, 'stop', 1; END;", "BEGIN;\r\n    THROW 50000")]
    [InlineData("BEGIN; THROW; END;", "BEGIN;\r\n    THROW;")]
    [InlineData(";THROW 50000, 'stop', 1;", ";THROW 50000")]
    [InlineData("SELECT 1;\n;MERGE dbo.a AS a USING dbo.b AS b ON a.id = b.id WHEN MATCHED THEN DELETE;", "DELETE;")]
    public void Empty_separators_do_not_become_a_statement_on_their_own(string source, string expected)
    {
        var text = Format(source);
        Assert.Contains(expected, text);
        Assert.DoesNotContain(text.Split('\n'), line => line.Trim() == ";");
    }

    [LocalProfilesTheory]
    [InlineData("INT DEFAULT ((1))", "DEFAULT 1")]
    [InlineData("VARCHAR(8) DEFAULT('AB')", "DEFAULT 'AB'")]
    [InlineData("VARCHAR(8) DEFAULT (HOST_NAME())", "DEFAULT HOST_NAME()")]
    [InlineData("DATE DEFAULT (CONVERT(DATE, GETDATE()))", "DEFAULT CONVERT(DATE, GETDATE())")]
    [InlineData("INT DEFAULT (1 + 2) * 3", "DEFAULT (1 + 2) * 3")]
    [InlineData("INT DEFAULT (/* pinned */ 1)", "/* pinned */")]
    [InlineData("INT DEFAULT (dbo.next_id())", "DEFAULT (dbo.next_id())")]
    public void Default_parentheses_are_removed_only_for_verified_atoms(string column, string expected)
    {
        var text = Format("CREATE TABLE dbo.t (id " + column + ");");
        Assert.Contains(expected, text);
        if (column.Contains("pinned")) Assert.Matches(@"\(\s*/\* pinned \*/\s*1\s*\)", text);
    }

    [LocalProfilesFact]
    public void Window_function_factor_retains_arithmetic_precedence_and_exact_names()
    {
        const string sql = "SELECT n - (ROW_NUMBER() OVER (ORDER BY n)) * 2 AS grp FROM dbo.t;";
        var text = Format(sql);
        Assert.Contains("n - ROW_NUMBER() OVER (ORDER BY n) * 2", text);
        Assert.Contains("(n - ROW_NUMBER() OVER (ORDER BY n)) * 2",
            Format(sql.Replace("n - (ROW_NUMBER", "(n - ROW_NUMBER")));
        var parser = new ScriptDomSqlParser();
        var original = parser.Parse(sql, SqlDialectVersion.Auto);
        Assert.False(SqlTokenSafety.PreservesTokens(original, parser.Parse(text.Replace("* 2", "* 3"), SqlDialectVersion.Auto), Profile));
        var disabled = Profile.With(rules: Profile.Rules.With("syntax.removeRedundantParentheses", RuleValue.FromBoolean(false)));
        Assert.False(SqlTokenSafety.PreservesTokens(original, parser.Parse(text, SqlDialectVersion.Auto), disabled));
        Assert.Contains("(ROW_NUMBER()", new ScriptDomSqlFormatter().Format(sql, disabled, new FormatRequest()).Text);
    }

    [LocalProfilesTheory]
    [InlineData("USE [WorkDb]", "USE WorkDb;")]
    [InlineData("SELECT [ItemId] FROM [WorkDb].[dbo].[Items]", "FROM WorkDb.dbo.Items;")]
    [InlineData("EXEC [WorkDb].[dbo].[ReadItems]", "EXEC WorkDb.dbo.ReadItems;")]
    [InlineData("USE[WorkDb]", "USE WorkDb;")]
    public void Profile_removes_optional_object_brackets_and_terminates_statements(string source, string expected)
    {
        var result = Format(source);
        Assert.Contains(expected, result);
        Assert.DoesNotContain("[", result);
    }

    [LocalProfilesTheory]
    [InlineData("IF @x=1 SELECT 1 ELSE IF @x=2 SELECT 2 ELSE IF @x=3 SELECT 3 ELSE SELECT 4")]
    [InlineData("IF @x=1 BEGIN SELECT 1 END ELSE IF @x=2 BEGIN SELECT 2 END ELSE IF @x=3 BEGIN SELECT 3 END ELSE BEGIN SELECT 4 END")]
    [InlineData("IF @var = 1\nBEGIN\n\tSELECT 1\nEND\n\tELSE IF @var = 2\n\tBEGIN\n\t\tSELECT 2\n\tEND\n\t\tELSE IF @var = 3\n\t\tBEGIN\n\t\t\tSELECT 3\n\t\tEND\nELSE SELECT 4")]
    public void Else_if_chain_keeps_every_else_at_the_original_if_column(string source)
    {
        var text = Format(source);
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var alternatives = lines.Where(line => line.TrimStart().StartsWith("ELSE", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, alternatives.Length);
        Assert.All(alternatives, line => Assert.StartsWith("ELSE", line));
        Assert.Equal(2, alternatives.Count(line => line.StartsWith("ELSE IF", StringComparison.Ordinal)));
    }

    [LocalProfilesTheory]
    [InlineData("SELECT [Group], [Order Details], [a]]b], [1st], [@NotAVariable] FROM [dbo].[Items]", "[Group]")]
    [InlineData("SELECT N'[dbo].[Items];', [NormalName] FROM [dbo].[Items] -- [keep];", "N'[dbo].[Items];'")]
    [InlineData("SELECT [Код] FROM [База].[Схема].[Таблица]", "База.Схема.Таблица;")]
    [InlineData("SELECT [Id] FROM [dbo].[#TempItems]", "dbo.#TempItems;")]
    [InlineData("SELECT \"QuotedName\" FROM [dbo].[Items]", "\"QuotedName\"")]
    public void Optional_brackets_do_not_change_required_quotes_literals_or_comments(string source, string preserved)
    {
        string text = Format(source);
        Assert.Contains(preserved, text);
        Assert.DoesNotContain(new ScriptDomSqlParser().Parse(text, SqlDialectVersion.Auto).Tokens,
            t => t.TokenType == TSqlTokenType.QuotedIdentifier && t.Text == "[dbo]");
        if (source.Contains("[Order Details]"))
            foreach (string name in new[] { "[Order Details]", "[a]]b]", "[1st]", "[@NotAVariable]" }) Assert.Contains(name, text);
        if (source.Contains("--")) Assert.Contains("-- [keep];", text);
    }

    [LocalProfilesFact]
    public void Adjacent_bracketed_column_and_alias_keep_separate_identifiers()
    {
        string text = Format("SELECT [ItemId][ItemAlias] FROM [dbo].[Items]");
        Assert.Contains("ItemId AS ItemAlias", text);
        var statement = Assert.IsType<SelectStatement>(Assert.IsType<TSqlScript>(new ScriptDomSqlParser()
            .Parse(text, SqlDialectVersion.Auto).Root).Batches.Single().Statements.Single());
        var column = Assert.IsType<SelectScalarExpression>(Assert.IsType<QuerySpecification>(statement.QueryExpression).SelectElements.Single());
        Assert.Equal("ItemAlias", column.ColumnName.Identifier.Value);
        Assert.Equal("ItemId", Assert.IsType<ColumnReferenceExpression>(column.Expression).MultiPartIdentifier.Identifiers.Single().Value);
    }

    [LocalProfilesTheory]
    [InlineData("USE [WorkDb]\nGO\nSELECT 1 -- keep\nGO\nPRINT 'x'", 3)]
    [InlineData("CREATE FUNCTION [dbo].[ReadItems]() RETURNS TABLE AS RETURN (SELECT [Id] FROM [dbo].[Items])", 1)]
    [InlineData("CREATE VIEW [dbo].[ItemView] AS SELECT [Id] FROM [dbo].[Items]", 1)]
    [InlineData("INSERT INTO [dbo].[Items] EXEC [dbo].[ReadItems]", 1)]
    [InlineData("retry: SELECT 1 GOTO retry", 2)]
    [InlineData("BEGIN TRY SELECT 1 END TRY BEGIN CATCH PRINT 'error' END CATCH", 3)]
    [InlineData("SELECT 1; SELECT 2;;", 3)]
    [InlineData("CREATE FUNCTION [dbo].[AddNumbers](@first INT, @second INT) RETURNS INT AS BEGIN RETURN @first + @second END", 2)]
    [InlineData("CREATE FUNCTION dbo.AddNumbers(@first INT, @second INT) RETURNS INT AS BEGIN RETURN @first + @second; END;", 2)]
    public void Semicolons_use_executable_statement_boundaries_and_preserve_existing_terminators(string source, int expectedCount)
    {
        string text = Format(source);
        var parsed = new ScriptDomSqlParser().Parse(text, SqlDialectVersion.Auto);
        Assert.Equal(expectedCount, parsed.Tokens.Count(t => t.Text == ";"));
        Assert.DoesNotContain("GO;", text);
        Assert.DoesNotContain("retry:;", text);
        if (source.Contains("--")) Assert.Contains("1; -- keep", text);
    }

    [LocalProfilesFact]
    public void Defaults_retain_brackets_and_missing_terminators_and_each_rule_can_be_disabled()
    {
        const string source = "USE [WorkDb]";
        var formatter = new ScriptDomSqlFormatter();
        Assert.Contains("[WorkDb]", formatter.Format(source, FormattingOptions.Default, new FormatRequest()).Text);
        Assert.DoesNotContain(";", formatter.Format(source, FormattingOptions.Default, new FormatRequest()).Text);
        var brackets = Profile.With(rules: Profile.Rules.With("syntax.removeOptionalBrackets", RuleValue.FromBoolean(false)));
        Assert.Contains("[WorkDb];", formatter.Format(source, brackets, new FormatRequest()).Text);
        var semicolons = Profile.With(rules: Profile.Rules.With("syntax.addSemicolons", RuleValue.FromBoolean(false)));
        Assert.Contains("USE WorkDb", formatter.Format(source, semicolons, new FormatRequest()).Text);
        Assert.DoesNotContain(";", formatter.Format(source, semicolons, new FormatRequest()).Text);
    }

    [LocalProfilesFact]
    public void Bracket_removal_composes_with_explicit_identifier_and_alias_casing()
    {
        const string source = "SELECT [ItemId][ItemAlias] FROM [dbo].[Items]";
        var options = Profile.With(rules: Profile.Rules.With("textCase.identifier", RuleValue.FromChoice("upper"))
            .With("textCase.alias", RuleValue.FromChoice("lower")));
        var formatter = new ScriptDomSqlFormatter();
        var result = formatter.Format(source, options, new FormatRequest());
        Assert.True(result.Changed);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code is "TSF3006" or "TSF3007");
        Assert.Contains("ITEMID AS itemalias", result.Text);
        Assert.Contains("DBO.ITEMS;", result.Text);
        Assert.Equal(result.Text, formatter.Format(result.Text, options, new FormatRequest()).Text);
        var selection = new EditorSqlFormatter().Format(source, options, new SqlTextSpan(source.IndexOf("[ItemId]"), "[ItemId]".Length));
        Assert.Equal("ITEMID", selection.Edits.Single().NewText);
        Assert.Contains("[ItemAlias] FROM [dbo].[Items]", selection.Text);
    }

    [LocalProfilesFact]
    public void Disabled_regions_keep_optional_brackets_and_missing_semicolons()
    {
        const string region = "\nSELECT [Id] FROM [dbo].[Items]\n";
        string source = "-- SQL Prompt formatting off" + region + "-- SQL Prompt formatting on\nSELECT [Id] FROM [dbo].[Items]";
        string text = Format(source);
        Assert.Contains("-- SQL Prompt formatting off" + region + "-- SQL Prompt formatting on", text);
        Assert.Contains("FROM dbo.Items;", text);
    }

    [LocalProfilesTheory]
    [InlineData("SELECT [Id] FROM [dbo].[Items] WHERE [Id]=1", "WHERE [Id]=1", "WHERE Id = 1")]
    [InlineData("SELECT [Id] FROM [dbo].[Items] WHERE [Id]=1", "[Id]", "Id")]
    [InlineData("USE [FirstDb]\nUSE [SecondDb]", "USE [SecondDb]", "USE SecondDb;")]
    public void Selection_keeps_outside_text_and_does_not_terminate_an_enclosing_statement(string source, string selection, string expected)
    {
        int start = source.IndexOf(selection, StringComparison.Ordinal);
        var result = new EditorSqlFormatter().Format(source, Profile, new SqlTextSpan(start, selection.Length));
        Assert.True(result.Changed, string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        Assert.StartsWith(source.Substring(0, start), result.Text);
        Assert.EndsWith(source.Substring(start + selection.Length), result.Text);
        Assert.Equal(expected, result.Edits.Single().NewText);
    }

    [LocalProfilesTheory]
    [InlineData("CREATE VIEW [dbo].[ItemView] AS SELECT [Id] FROM [dbo].[Items]", "SELECT [Id] FROM [dbo].[Items]", 0)]
    [InlineData("CREATE FUNCTION [dbo].[ReadItems]() RETURNS TABLE AS RETURN (SELECT [Id] FROM [dbo].[Items])", "SELECT [Id] FROM [dbo].[Items]", 0)]
    [InlineData("SELECT [First] FROM [dbo].[Items] WHERE [Id]=1\nSELECT [Second] FROM [dbo].[Items]", "WHERE [Id]=1\nSELECT [Second] FROM [dbo].[Items]", 1)]
    public void Contextual_selection_terminates_only_complete_executable_statements(string source, string selection, int terminators)
    {
        int start = source.IndexOf(selection, StringComparison.Ordinal);
        var result = new EditorSqlFormatter().Format(source, Profile, new SqlTextSpan(start, selection.Length));
        Assert.True(result.Changed);
        Assert.StartsWith(source.Substring(0, start), result.Text);
        Assert.EndsWith(source.Substring(start + selection.Length), result.Text);
        var replacement = result.Edits.Single().NewText;
        Assert.Contains("FROM dbo.Items", replacement);
        Assert.Equal(terminators, new ScriptDomSqlParser().Parse(result.Text, SqlDialectVersion.Auto).Tokens.Count(t => t.Text == ";"));
        Assert.True(new ScriptDomSqlParser().Parse(result.Text, SqlDialectVersion.Auto).ParseSucceeded);
    }

    [LocalProfilesFact]
    public void Real_nested_if_keeps_its_indent_while_the_outer_else_chain_stays_flat()
    {
        string text = Format("IF @outer=1 BEGIN IF @inner=1 SELECT 1 ELSE SELECT 2 END ELSE IF @outer=2 SELECT 3 ELSE SELECT 4");
        Assert.Contains("\r\n    IF @inner", text);
        Assert.Contains("\r\n    ELSE\r\n", text);
        Assert.Contains("\r\nELSE IF @outer", text);
    }

    [LocalProfilesFact]
    public void User_reported_chain_matches_the_requested_layout()
    {
        const string source = "IF @var = 1\nBEGIN\n\tSELECT 1\nEND\n\tELSE IF @var = 2\n\tBEGIN\n\t\tSELECT 2\n\tEND\n\t\tELSE IF @var = 3\n\t\tBEGIN\n\t\t\tSELECT 3\n\t\tEND";
        const string expected = "IF @var = 1\nBEGIN\n    SELECT 1;\nEND;\nELSE IF @var = 2\nBEGIN\n    SELECT 2;\nEND;\nELSE IF @var = 3\nBEGIN\n    SELECT 3;\nEND;";
        Assert.Equal(expected, Format(source).Replace("\r\n", "\n").TrimEnd());
    }

    [LocalProfilesFact]
    public void Expression_selection_keeps_parentheses_elsewhere_in_the_same_query()
    {
        const string prefix = "SELECT (ROW_NUMBER() OVER (ORDER BY n)) * 2, ";
        const string expression = "i+1";
        const string suffix = " FROM dbo.t;";
        var result = new EditorSqlFormatter().Format(prefix + expression + suffix, Profile,
            new SqlTextSpan(prefix.Length, expression.Length));
        Assert.Empty(result.Diagnostics);
        Assert.Equal(prefix + "i + 1" + suffix, result.Text);
    }

    [LocalProfilesTheory]
    [InlineData("create table [dbo].[t] (id int default (1));", "DEFAULT 1")]
    [InlineData("select 1 -- note\n;with c as (SELECT 2 AS x) select x from c;", "SELECT 1; -- note")]
    [InlineData("SELECT (ROW_NUMBER() OVER (ORDER BY n)) * 2 FROM dbo.t;", "SELECT ROW_NUMBER()")]
    public void Complete_selection_validates_syntax_edits_inside_the_span_only(string sql, string expected)
    {
        const string prefix = "SELECT 0;\r\n";
        const string suffix = "\r\nCREATE TABLE dbo.other (n INT DEFAULT (2));";
        var result = new EditorSqlFormatter().Format(prefix + sql + suffix, Profile, new SqlTextSpan(prefix.Length, sql.Length));
        Assert.Empty(result.Diagnostics);
        Assert.StartsWith(prefix, result.Text);
        Assert.EndsWith(suffix, result.Text);
        Assert.Contains(expected, result.Edits.Single().NewText);
        Assert.DoesNotContain("GO", result.Text);
    }

    [LocalProfilesFact]
    public void Final_go_requires_a_complete_sql_file_and_an_explicit_profile_setting()
    {
        const string sql = "select 1";
        var formatter = new ScriptDomSqlFormatter();
        var file = FormatRequest.ForFile("db/entry.SQL");
        var plain = formatter.Format(sql, Profile, new FormatRequest());
        Assert.Equal("SELECT 1;\r\n", plain.Text);
        Assert.Equal(plain.Text, formatter.Format(sql, Profile, FormatRequest.ForFile("snippet.txt")).Text);
        Assert.Equal(plain.Text, formatter.Format(sql, Profile, FormatRequest.ForFile(null)).Text);
        Assert.DoesNotContain("GO", formatter.Format(sql, FormattingOptions.Default, file).Text);
        var off = Profile.With(rules: Profile.Rules.With("syntax.addFinalGo", RuleValue.FromBoolean(false)));
        Assert.Equal(plain.Text, formatter.Format(sql, off, file).Text);
        Assert.Equal("SELECT 1;\r\nGO\r\n", formatter.Format(sql, Profile, file).Text);
        var parser = new ScriptDomSqlParser();
        Assert.False(SqlTokenSafety.PreservesTokens(parser.Parse(sql, SqlDialectVersion.Auto),
            parser.Parse("SELECT 1;\r\nGO\r\n", SqlDialectVersion.Auto), Profile));
        var selection = new SqlTextSpan(0, sql.Length);
        foreach (var result in new[]
        {
            formatter.Format(sql, Profile, new FormatRequest(FormatScope.Selection, selection)),
            formatter.Format(sql, Profile, new FormatRequest(FormatScope.Statement, new SqlTextSpan(2, 0))),
            new EditorSqlFormatter().Format(sql, Profile, selection)
        })
        {
            Assert.True(result.Changed);
            Assert.DoesNotContain("GO", result.Text);
        }
    }

    [LocalProfilesTheory]
    [InlineData(false, "SELECT 1;")]
    [InlineData(true, "SELECT ROW_NUMBER() OVER (ORDER BY e.id) AS rn FROM dbo.events AS e;")]
    public void Missing_go_uses_the_configured_break_on_the_first_pass(bool windows, string sql)
    {
        var profile = Profile;
        var options = profile.With(general: new GeneralOptions(lineEnding: TSqlFormatter.Core.Layout.DocLineEnding.Lf),
            rules: profile.Rules.With("layout.windowFunctionSingleLine", RuleValue.FromBoolean(windows)));
        var formatter = new ScriptDomSqlFormatter();
        var file = FormatRequest.ForFile("entry.sql");
        var first = formatter.Format(sql, options, file);
        Assert.Empty(first.Diagnostics);
        Assert.EndsWith(";\nGO\r\n", first.Text);
        Assert.Equal(first.Text, formatter.Format(first.Text, options, file).Text);
    }

    [LocalProfilesTheory]
    [InlineData("SELECT 1; -- end", "SELECT 1; -- end\r\nGO\r\n")]
    [InlineData("SELECT 1;\n/* end */\n", "/* end */\r\nGO\r\n")]
    [InlineData("SELECT 1;\nGO\n\n", "SELECT 1;\r\nGO\r\n")]
    [InlineData("SELECT 1;\nGO -- end", "GO -- end\r\n")]
    [InlineData("SELECT 1;\nGO\n-- end", "-- end\r\n")]
    [InlineData("SELECT N'a\nGO\nb';", "N'a\nGO\nb';\r\nGO\r\n")]
    [InlineData("SELECT 1;\nGO\nSELECT 2", "SELECT 2;\r\nGO\r\n")]
    public void File_ending_is_idempotent_and_does_not_duplicate_go(string sql, string suffix)
    {
        var formatter = new ScriptDomSqlFormatter();
        var request = FormatRequest.ForFile("object.sql");
        var result = formatter.Format(sql, Profile, request);
        Assert.True(result.ParseSucceeded);
        Assert.Empty(result.Diagnostics);
        Assert.EndsWith(suffix, result.Text);
        Assert.False(formatter.Format(result.Text, Profile, request).Changed);
        var parsed = new ScriptDomSqlParser().Parse(result.Text, SqlDialectVersion.Auto);
        Assert.Equal(sql.Contains("SELECT 2") ? 2 : 1, parsed.Tokens.Count(t => t.TokenType == TSqlTokenType.Go));
    }

    [LocalProfilesTheory]
    [InlineData("")]
    [InlineData("-- no statements")]
    [InlineData("  \n\t")]
    [InlineData("SELECT 1;\n-- SQL Prompt formatting off\nselect  2")]
    [InlineData("-- SQL Prompt formatting off\nselect  1\n-- SQL Prompt formatting on")]
    public void Empty_and_protected_tails_do_not_receive_a_batch_separator(string sql)
    {
        var result = new ScriptDomSqlFormatter().Format(sql, Profile, FormatRequest.ForFile("object.sql"));
        Assert.DoesNotContain("GO", result.Text);
        if (sql.Contains("off")) Assert.Contains(sql.Substring(sql.IndexOf("-- SQL", StringComparison.Ordinal)), result.Text);
    }

    [LocalProfilesFact]
    public void Unsupported_batch_repeat_count_is_reported_and_left_intact()
    {
        const string sql = "select 1\nGO 2\n";
        var result = new ScriptDomSqlFormatter().Format(sql, Profile, FormatRequest.ForFile("object.sql"));
        Assert.False(result.ParseSucceeded);
        Assert.Equal(sql, result.Text);
        Assert.Contains(result.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Error);
    }

    [LocalProfilesFact]
    public void Syntax_controls_roundtrip_and_preview_the_same_file_as_the_editor()
    {
        var imported = new SettingsEditorModel();
        imported.Import(new SettingsEditorModel(Profile).Export());
        foreach (var key in new[] { "syntax.addFinalGo", "syntax.removeRedundantParentheses" })
        {
            Assert.False(FormattingOptions.Default.Rules.Get(key).Boolean);
            Assert.True(imported.Options.Rules.Get(key).Boolean);
            var field = imported.Fields.Single(f => f.RuleKey == key);
            foreach (var ru in new[] { true, false })
            {
                var presentation = new SettingsPresentation(ru);
                Assert.Equal("global.basics", presentation.PageId(field));
                Assert.NotEmpty(presentation.Title(field));
                var preview = SettingsPreview.Format(presentation.Example(field), imported.Options);
                Assert.Empty(preview.Diagnostics);
                Assert.Contains("DEFAULT 1", preview.Result!.Text);
                Assert.EndsWith("\r\nGO\r\n", preview.Result.Text);
            }
        }
    }

    [LocalProfilesFact]
    public void Token_validation_accepts_only_the_requested_bracket_and_terminator_edits()
    {
        var parser = new ScriptDomSqlParser();
        var before = parser.Parse("SELECT [Id] FROM [dbo].[Items]", SqlDialectVersion.Auto);
        var allowed = parser.Parse("SELECT Id FROM dbo.Items;", SqlDialectVersion.Auto);
        Assert.True(SqlTokenSafety.PreservesTokens(before, allowed, Profile));
        Assert.False(SqlTokenSafety.PreservesTokens(before, allowed, FormattingOptions.Default));
        Assert.False(SqlTokenSafety.PreservesTokens(before, parser.Parse("SELECT OtherId FROM dbo.Items;", SqlDialectVersion.Auto), Profile));
        Assert.False(SqlTokenSafety.PreservesTokens(before, parser.Parse("SELECT Id FROM dbo.Items;;", SqlDialectVersion.Auto), Profile));
    }

    private static string Format(string source)
    {
        var formatter = new ScriptDomSqlFormatter();
        var result = formatter.Format(source, Profile, new FormatRequest());
        Assert.True(result.ParseSucceeded);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Error);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code is "TSF3006" or "TSF3007");
        var parser = new ScriptDomSqlParser();
        Assert.True(SqlTokenSafety.PreservesTokens(parser.Parse(source, SqlDialectVersion.Auto), parser.Parse(result.Text, SqlDialectVersion.Auto), Profile));
        Assert.Equal(result.Text, formatter.Format(result.Text, Profile, new FormatRequest()).Text);
        return result.Text;
    }
}
