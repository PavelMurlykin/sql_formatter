using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class SqlPromptAdditionalObjectsTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    [Theory]
    [InlineData("Columns.sql", "AS YEAR(start_on)", "-- following year")] // FM0269, FM0471
    [InlineData("Modules.sql", "-- Reject updates", "ROLLBACK;")] // FL0272, FM0218, FM0276
    public void ProfileA_object_definitions_keep_expressions_blocks_and_comments(string file, string first, string second)
    {
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", file)));
        Assert.Contains(first, text);
        Assert.Contains(second, text);
    }

    [Theory]
    [InlineData("inherit", true)]
    [InlineData("always", true)]
    [InlineData("multiple", true)]
    [InlineData("never", false)]
    [InlineData("ifLong", false)]
    public void Function_parameter_wrapping_is_independent_of_procedure_parameters(string mode, bool stacked)
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.functionParameters", RuleValue.FromChoice(mode)));
        const string source = "CREATE FUNCTION dbo.AddNumbers(@first INT, @second INT) RETURNS INT AS BEGIN RETURN @first + @second; END;";
        var text = Verify(source, options);
        Assert.Equal(stacked, !text.Contains("@first INT, @second INT)", StringComparison.Ordinal));
        var procedure = Verify("CREATE PROCEDURE dbo.AddNumbers @first INT, @second INT AS SELECT @first + @second;", options);
        Assert.Contains("\n    @first", procedure);
        Assert.Contains("\n    , @second", procedure);
    }

    [Fact]
    public void Long_function_headers_expand_and_align_types_and_defaults()
    {
        const string source = "CREATE FUNCTION dbo.CalculateTotal(@firstParameterWithLongName INT = 1, @secondParameterWithLongName DECIMAL(18, 8) = 2, @thirdParameterWithLongName VARCHAR(100) = 'Sample', @fourthParameterWithLongName BIGINT = 4) RETURNS INT AS BEGIN RETURN 1; END;";
        var text = Verify(source);
        Assert.StartsWith("CREATE FUNCTION dbo.CalculateTotal\n(\n    @firstParameterWithLongName", text);
        Assert.Contains("\n)\nRETURNS", text);
        var lines = text.Split('\n').Where(l => l.Contains(" = ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, lines.Length);
        Assert.Single(lines.Select(l => l.IndexOf('=')).Distinct());
    }

    [Fact]
    public void Parameter_comments_force_a_safe_multiline_function_header()
    {
        var text = Verify("CREATE FUNCTION dbo.F(@id INT, -- keep parameter meaning\n @name VARCHAR(20)) RETURNS INT AS BEGIN RETURN @id; END;");
        Assert.Contains("-- keep parameter meaning", text);
        Assert.StartsWith("CREATE FUNCTION dbo.F\n(", text);
    }

    [Fact]
    public void Temporal_period_and_inline_indexes_keep_their_own_closing_parentheses()
    {
        var text = Verify("CREATE TABLE dbo.HistoryItems (Id INT NOT NULL, ValidFrom DATETIME2 GENERATED ALWAYS AS ROW START NOT NULL, ValidTo DATETIME2 GENERATED ALWAYS AS ROW END NOT NULL, PERIOD FOR SYSTEM_TIME(ValidFrom, ValidTo), INDEX IX_Items NONCLUSTERED (Id ASC));");
        Assert.Contains("PERIOD FOR SYSTEM_TIME(ValidFrom, ValidTo)", text);
        Assert.Contains("INDEX IX_Items NONCLUSTERED (Id ASC)", text);
        Assert.Contains("\n);", text);
    }

    [Fact]
    public void Derived_table_alias_columns_do_not_capture_the_query_closing_parenthesis()
    {
        var text = Verify("SELECT d.Id FROM (SELECT Id FROM dbo.Items WHERE Description IS NOT NULL AND Amount > 0 AND StatusCode = 'A sufficiently long status description to expand the derived query') AS d(Id);");
        Assert.Contains(") AS d(Id);", text);
        Assert.DoesNotContain("d(Id\n", text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Column_constraint_alignment_can_be_disabled_independently(bool align)
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.alignDdlConstraints", RuleValue.FromBoolean(align)).With("layout.parenthesesCompact", RuleValue.FromThreshold(new ThresholdRule(false, 120))));
        var text = Verify("CREATE TABLE dbo.Items (Id INT NOT NULL, Description VARCHAR(30) NULL, Amount DECIMAL(18, 2) NOT NULL);", options);
        var lines = text.Split('\n').Where(l => l.Contains(" NULL", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, lines.Length);
        var positions = lines.Select(l => l.IndexOf("NOT NULL", StringComparison.Ordinal) is var i && i >= 0
            ? i : l.IndexOf("NULL", StringComparison.Ordinal)).Distinct().Count();
        Assert.Equal(align ? 1 : 3, positions);
    }

    [Fact]
    public void Column_constraints_can_align_without_type_alignment()
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.alignDdlTypes", RuleValue.FromBoolean(false))
            .With("layout.parenthesesCompact", RuleValue.FromThreshold(new ThresholdRule(false, 120))));
        var text = Verify("CREATE TABLE dbo.Items (Id INT NOT NULL, Description VARCHAR(30) NULL, Amount DECIMAL(18, 2) NOT NULL);", options);
        var lines = text.Split('\n').Where(l => l.Contains(" NULL", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, lines.Length);
        Assert.Single(lines.Select(l => l.IndexOf("NOT NULL", StringComparison.Ordinal) is var i && i >= 0
            ? i : l.IndexOf("NULL", StringComparison.Ordinal)).Distinct());
        Assert.Contains("Id INT", text);
        Assert.Contains("Description VARCHAR(30)", text);
    }

    [Fact]
    public void Join_boolean_operators_indent_from_on_and_where_from_the_query()
    {
        var text = Verify("CREATE VIEW dbo.ItemsView AS SELECT i.Id, i.Description FROM dbo.Items AS i INNER JOIN dbo.OtherItems AS o ON o.Id = i.Id AND o.Status = 'Active' WHERE i.Amount > 0 AND i.Status = 'Available';");
        Assert.Contains("\n        ON o.Id = i.Id\n            AND o.Status = 'Active'", text);
        Assert.Contains("\n    WHERE i.Amount > 0\n        AND i.Status = 'Available'", text);
    }

    [Fact]
    public void Return_select_and_nested_joins_use_their_own_statement_columns()
    {
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Queries.sql")));
        Assert.Contains("    RETURN SELECT\n               item_id", text);
        Assert.Contains("\n           FROM dbo.items\n           WHERE owner_id", text);
        Assert.Contains("-- visible label\n    FROM dbo.labels AS l\n    INNER JOIN dbo.languages AS t\n        ON", text);
        Assert.Contains("\n) AS b\n    ON b.item_id", text);
    }

    [Theory]
    [InlineData(55)]
    [InlineData(120)]
    [InlineData(160)]
    public void Subquery_threshold_is_exclusive_even_in_a_short_outer_statement(int limit)
    {
        var options = Profile.With(general: new GeneralOptions(200), rules: Profile.Rules
            .With("layout.subqueryCompact", RuleValue.FromThreshold(new ThresholdRule(true, limit)))
            .With("layout.dmlCompact", RuleValue.FromThreshold(new ThresholdRule(true, 200))));
        const string prefix = "(SELECT id FROM dbo.items WHERE code = '";
        const string suffix = "')";
        foreach (int length in new[] { limit - 1, limit, limit + 1 })
        {
            var query = prefix + new string('x', length - prefix.Length - suffix.Length) + suffix;
            var text = Verify("SELECT 1 WHERE EXISTS " + query + ";", options);
            Assert.Equal(length < limit, text.Contains(query, StringComparison.Ordinal));
            if (length >= limit) Assert.Contains("EXISTS\n(\n    SELECT id\n    FROM dbo.items\n    WHERE", text);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Subquery_width_includes_the_prefix_on_the_same_line(int delta)
    {
        const string header = "IF NOT EXISTS (SELECT id FROM dbo.items WHERE id = 1)";
        var options = Profile.With(general: new GeneralOptions(header.Length + delta));
        var text = Verify(header + " RETURN;", options);
        Assert.Equal(delta >= 0, text.StartsWith(header, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(119)]
    [InlineData(120)]
    [InlineData(121)]
    public void In_list_uses_the_parentheses_threshold_for_the_entire_list(int length)
    {
        var list = "'a', '" + new string('x', length - 7) + "'";
        var text = Verify("SELECT id FROM dbo.items WHERE code IN (" + list + ");");
        Assert.Equal(length < 120, text.Contains("IN (" + list + ")", StringComparison.Ordinal));
        if (length >= 120) Assert.Contains("IN\n(\n    'a'\n    , '", text);
    }

    [Theory]
    [InlineData(55)]
    [InlineData(120)]
    [InlineData(160)]
    public void Cast_and_xml_subqueries_have_no_inner_padding(int limit)
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.subqueryCompact",
            RuleValue.FromThreshold(new ThresholdRule(true, limit))));
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Casts.sql")), options);
        Assert.Contains("CAST(CASE WHEN", text);
        Assert.Equal(2, text.Split("FOR XML", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("CAST( ", text);
        Assert.DoesNotContain(") )", text);
        if (limit > 55) Assert.Equal(2, text.Split("CAST((SELECT", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void Nested_boolean_groups_keep_their_own_closing_lines_around_a_long_subquery()
    {
        var text = Verify("SELECT id FROM dbo.items WHERE flag = 1 AND (@id = id OR EXISTS "
            + "(SELECT 1 FROM dbo.staging AS s WHERE s.id = id AND s.is_active = 1));");
        Assert.Contains("AND\n    (\n        @id = id\n        OR EXISTS\n        (\n            SELECT", text);
        Assert.Contains("\n        )\n    );", text);
    }

    [Fact]
    public void Cte_after_a_leading_comma_keeps_the_with_anchor_and_protected_order_by()
    {
        const string region = "-- SQL Prompt formatting off\n    ORDER BY id\n    -- SQL Prompt formatting on";
        var text = Verify("WITH a AS (SELECT id FROM dbo.items)\n     , b AS\n(\n    SELECT TOP (1) id FROM a\n    "
            + region + "\n)\nSELECT id FROM b;");
        Assert.Contains(", b AS\n(\n    SELECT TOP (1)", text);
        Assert.Contains("\n    FROM a\n    " + region + "\n)", text);
    }

    [Fact]
    public void Short_conditional_calls_compact_the_inner_expression_and_close_together()
    {
        var text = Verify("SET @result = COALESCE(\n    @value,\n    IIF(\n        CHARINDEX('/', @path) > 0,"
            + "\n        LEFT(@path,\n            CHARINDEX('/', @path) - 1),\n        @fallback\n    ),\n    '');");
        Assert.Contains("IIF(CHARINDEX('/', @path) > 0, LEFT(@path, CHARINDEX('/', @path) - 1), @fallback)", text);
        Assert.Contains("IIF(CASE", Verify("SET @ok = IIF( CASE WHEN @id = 1 THEN 1 ELSE 0 END = 1, 1, 0);"));
    }

    [Fact]
    public void Parenthesized_parameters_and_empty_windows_do_not_leave_partial_pairs()
    {
        var procedure = Verify("CREATE PROC dbo.p (\n    @name VARCHAR(20))\nAS\n    RETURN;");
        Assert.Contains("dbo.p\n(\n    @name VARCHAR(20)\n)", procedure);
        Assert.Contains("OVER ()", Verify("SELECT SUM(price) OVER () -- total\nFROM dbo.items;"));
    }

    [Fact]
    public void Expanded_values_and_window_keep_paired_delimiters()
    {
        var values = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Values.sql")));
        Assert.Contains("FROM\n(\n    VALUES\n        (1,", values);
        Assert.Contains("\n        , (2,", values);
        Assert.Contains("\n) AS v (id, label)", values);
        var options = Profile.With(rules: Profile.Rules
            .With("layout.parenthesesCompact", RuleValue.FromThreshold(new ThresholdRule(false, 120)))
            .With("layout.dmlCompact", RuleValue.FromThreshold(new ThresholdRule(false, 100))));
        var window = Verify("SELECT ROW_NUMBER() OVER (PARTITION BY dept ORDER BY id) AS rn FROM dbo.items;", options);
        Assert.Contains("OVER\n(\n    PARTITION BY dept\n    ORDER BY id\n) AS rn", window);
        var rows = Verify("INSERT dbo.items (id, code) VALUES (1, 'a'), (2, 'b');", options);
        Assert.Contains("\n, (\n    2\n    , 'b'\n  );", rows);
    }

    [Theory]
    [InlineData("INSERT dbo.dest (id) SELECT id FROM dbo.items WHERE id > 0;", "\nSELECT id\nFROM dbo.items\nWHERE")]
    [InlineData("UPDATE i SET code = 'a' FROM dbo.items AS i WHERE id = 1;", "\nFROM dbo.items AS i\nWHERE")]
    [InlineData("DELETE i FROM dbo.items AS i WHERE id = 1;", "\nFROM dbo.items AS i\nWHERE")]
    [InlineData("MERGE dbo.items AS i USING dbo.src AS s ON i.id = s.id WHEN MATCHED THEN DELETE;", "\nUSING dbo.src AS s")]
    public void Expanded_dml_anchors_clauses_to_the_statement(string source, string fragment)
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.dmlCompact",
            RuleValue.FromThreshold(new ThresholdRule(false, 100))));
        var text = Verify(source, options);
        Assert.Contains(fragment, text);
        if (source.StartsWith("MERGE", StringComparison.Ordinal)) Assert.Contains("\nWHEN MATCHED", text);
    }

    [Fact]
    public void New_layout_settings_are_disabled_by_default_and_survive_profile_exchange()
    {
        Assert.Equal("inherit", FormattingOptions.Default.Rules.Get("layout.functionParameters").Choice);
        Assert.False(FormattingOptions.Default.Rules.Get("layout.alignDdlConstraints").Boolean);
        var editor = new SettingsEditorModel(Profile);
        var restored = new SettingsEditorModel();
        restored.Import(editor.Export());
        Assert.Equal("ifLong", restored.Options.Rules.Get("layout.functionParameters").Choice);
        Assert.True(restored.Options.Rules.Get("layout.alignDdlConstraints").Boolean);
    }

    private static string Verify(string source, FormattingOptions? options = null)
    {
        var formatter = new ScriptDomSqlFormatter();
        options ??= Profile;
        var first = formatter.Format(source, options, new FormatRequest());
        Assert.True(first.ParseSucceeded);
        Assert.DoesNotContain(first.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Error);
        Assert.DoesNotContain(first.Diagnostics, d => d.Code is "TSF3006" or "TSF3007");
        Assert.Equal(first.Text, formatter.Format(first.Text, options, new FormatRequest()).Text);
        var parser = new ScriptDomSqlParser();
        Assert.Equal(Tokens(parser.Parse(source, SqlDialectVersion.Auto)), Tokens(parser.Parse(first.Text, SqlDialectVersion.Auto)));
        return first.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Tokens(SqlParseResult p) => p.Tokens
        .Where(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile))
        .Select(t => t.TokenType is TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral
            or TSqlTokenType.QuotedIdentifier or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment
            ? t.Text : t.Text.ToUpperInvariant());
}
