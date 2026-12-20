using Microsoft.SqlServer.TransactSql.ScriptDom;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.Core.Tests;

public sealed class SqlPromptAdditionalObjectsTests
{
    private static FormattingOptions Profile => new SqlFormatterConfigurationSerializer().Deserialize(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NativeProfiles", "ProfileA.json")));

    [LocalProfilesTheory]
    [InlineData("Columns.sql", "AS YEAR(start_on)", "-- following year")] // FM0269, FM0471
    [InlineData("Modules.sql", "-- Reject updates", "ROLLBACK TRANSACTION;")] // FL0272, FM0218, FM0276
    public void ProfileA_object_definitions_keep_expressions_blocks_and_comments(string file, string first, string second)
    {
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", file)));
        Assert.Contains(first, text);
        Assert.Contains(second, text);
    }

    [LocalProfilesTheory]
    [InlineData("TOP (2)")]
    [InlineData("DISTINCT")]
    public void Query_modifiers_use_the_configured_list_indent_even_after_comments(string modifier)
    {
        var options = Profile.With(rules: Profile.Rules.With("layout.listIndent",
            RuleValue.FromIndent(new IndentRule(true, 2))));
        var text = Verify($"SELECT {modifier} id, label -- keep\n, code FROM dbo.items;", options);
        Assert.Contains($"{modifier}\n        id\n        , label -- keep\n        , code", text);
    }

    [LocalProfilesFact]
    public void Parentheses_at_the_start_of_a_list_item_preserve_its_indent()
    {
        var text = Verify("SELECT ((1 + 2)) * -- keep\n    (3) AS a, b, -- last\n    SUM(c) OVER () FROM dbo.items;",
            Profile.With(rules: Profile.Rules.With("syntax.simplifyGrouping", RuleValue.FromBoolean(false))));
        Assert.Contains("SELECT\n    ((1 + 2)) * -- keep", text);
        Assert.Contains("\n    , b, -- last\n      SUM(c)", text);
    }

    [LocalProfilesFact]
    public void Scalar_subquery_stays_with_its_comma_and_protected_item_sets_the_list_column()
    {
        const string region = "-- SQL Prompt formatting off\n                id\n                -- SQL Prompt formatting on";
        var text = Verify("SELECT 1 AS id, (SELECT\n                " + region +
            "\n, label FROM dbo.items FOR JSON PATH) AS details;");
        Assert.Contains("\n    , (\n", text);
        Assert.Contains(region + "\n                , label", text);
        Assert.Contains("\n      ) AS details;", text);
    }

    [LocalProfilesFact]
    public void Comment_alignment_preserves_headers_and_does_not_pad_commas()
    {
        var text = Verify("-- header\nSELECT id, -- id\n    label, -- label\n    code -- last\nFROM dbo.items;");
        Assert.StartsWith("-- header\n", text);
        Assert.Contains("id, -- id\n    label, -- label\n    code -- last", text);
        var later = Verify("SELECT id, code, -- keep\n label FROM dbo.items;");
        Assert.Contains("\n    , code, -- keep\n      label", later);
    }

    [LocalProfilesTheory]
    [InlineData("CREATE TABLE dbo.items")]
    [InlineData("CREATE TABLE #items")]
    [InlineData("DECLARE @items TABLE")]
    [InlineData("CREATE TYPE dbo.items AS TABLE")]
    public void Computed_as_is_aligned_with_types_without_padding_the_expression(string header)
    {
        var source = header + "\n(\n    id INT NOT NULL\n        , code VARCHAR(20) NULL\n    , long_computed_name AS id * 2\n);";
        var options = Profile.With(rules: Profile.Rules.With("layout.parenthesesCompact",
            RuleValue.FromThreshold(new ThresholdRule(false, 120))));
        var lines = Verify(source, options).Split('\n');
        var id = Assert.Single(lines.Where(l => l.Contains("INT ", StringComparison.Ordinal)));
        var code = Assert.Single(lines.Where(l => l.Contains("VARCHAR", StringComparison.Ordinal)));
        var computed = Assert.Single(lines.Where(l => l.Contains("AS id * 2", StringComparison.Ordinal)));
        Assert.StartsWith("    , code", code);
        Assert.Equal(id.IndexOf("INT", StringComparison.Ordinal), code.IndexOf("VARCHAR", StringComparison.Ordinal));
        Assert.Equal(id.IndexOf("INT", StringComparison.Ordinal), computed.IndexOf("AS id", StringComparison.Ordinal));
    }

    [LocalProfilesFact]
    public void Multiline_constraint_keeps_the_whole_column_list_expanded()
    {
        var text = Verify("CREATE TABLE dbo.items (\n    id INT NOT NULL,\n    label VARCHAR(10) NULL\n    CONSTRAINT UQ_items_label UNIQUE (label)\n);");
        Assert.Contains("dbo.items\n(\n    id", text);
        Assert.Contains("\n    , label", text);
        Assert.EndsWith("\n);\n", text);
    }

    [LocalProfilesFact]
    public void Trigger_block_and_execute_as_option_have_independent_boundaries()
    {
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Modules.sql")));
        Assert.StartsWith("-- Reject updates\nCREATE TRIGGER", text);
        Assert.Contains("AFTER UPDATE AS\nBEGIN\n    ROLLBACK TRANSACTION;\nEND;", text);
        Assert.Contains("WITH EXECUTE AS CALLER -- use current permissions\nBEGIN", text);
        var withAs = Verify("CREATE FUNCTION dbo.f() RETURNS INT WITH EXECUTE AS CALLER AS BEGIN RETURN 1; END;");
        Assert.Contains("WITH EXECUTE AS CALLER\nAS\nBEGIN", withAs);
    }

    [LocalProfilesTheory]
    [InlineData("'a\n  b'")]
    [InlineData("N'a\r\n  b''c'")]
    [InlineData("N'a\rb'")]
    public void Multiline_literals_are_exact_while_surrounding_types_are_formatted(string literal)
    {
        var source = "DECLARE @id int;\nSELECT " + literal + ", @id;";
        var formatter = new ScriptDomSqlFormatter();
        var result = formatter.Format(source, Profile, new FormatRequest());
        Assert.True(result.ParseSucceeded);
        Assert.Contains("DECLARE @id INT;", result.Text);
        Assert.Contains(literal, result.Text);
        Assert.Contains("\r\n    , @id;", result.Text);
        Assert.Equal(result.Text, formatter.Format(result.Text, Profile, new FormatRequest()).Text);
    }

    [LocalProfilesFact]
    public void Profile_does_not_add_a_leading_blank_line_to_an_empty_file()
    {
        var result = new ScriptDomSqlFormatter().Format("", Profile, new FormatRequest());
        Assert.False(result.Changed);
        Assert.Equal("", result.Text);
    }

    [LocalProfilesTheory]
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

    [LocalProfilesFact]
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

    [LocalProfilesFact]
    public void Parameter_comments_force_a_safe_multiline_function_header()
    {
        var text = Verify("CREATE FUNCTION dbo.F(@id INT, -- keep parameter meaning\n @name VARCHAR(20)) RETURNS INT AS BEGIN RETURN @id; END;");
        Assert.Contains("-- keep parameter meaning", text);
        Assert.StartsWith("CREATE FUNCTION dbo.F\n(", text);
    }

    [LocalProfilesFact]
    public void Temporal_period_and_inline_indexes_keep_their_own_closing_parentheses()
    {
        var text = Verify("CREATE TABLE dbo.HistoryItems (Id INT NOT NULL, ValidFrom DATETIME2 GENERATED ALWAYS AS ROW START NOT NULL, ValidTo DATETIME2 GENERATED ALWAYS AS ROW END NOT NULL, PERIOD FOR SYSTEM_TIME(ValidFrom, ValidTo), INDEX IX_Items NONCLUSTERED (Id ASC));");
        Assert.Contains("PERIOD FOR SYSTEM_TIME(ValidFrom, ValidTo)", text);
        Assert.Contains("INDEX IX_Items NONCLUSTERED (Id ASC)", text);
        Assert.Contains("\n);", text);
    }

    [LocalProfilesFact]
    public void Derived_table_alias_columns_do_not_capture_the_query_closing_parenthesis()
    {
        var text = Verify("SELECT d.Id FROM (SELECT Id FROM dbo.Items WHERE Description IS NOT NULL AND Amount > 0 AND StatusCode = 'A sufficiently long status description to expand the derived query') AS d(Id);");
        Assert.Contains(") AS d(Id);", text);
        Assert.DoesNotContain("d(Id\n", text);
    }

    [LocalProfilesTheory]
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

    [LocalProfilesFact]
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

    [LocalProfilesFact]
    public void Join_boolean_operators_indent_from_on_and_where_from_the_query()
    {
        var text = Verify("CREATE VIEW dbo.ItemsView AS SELECT i.Id, i.Description FROM dbo.Items AS i INNER JOIN dbo.OtherItems AS o ON o.Id = i.Id AND o.Status = 'Active' WHERE i.Amount > 0 AND i.Status = 'Available';");
        Assert.Contains("\n        ON o.Id = i.Id\n            AND o.Status = 'Active'", text);
        Assert.Contains("\n    WHERE i.Amount > 0\n        AND i.Status = 'Available'", text);
    }

    [LocalProfilesFact]
    public void Return_select_and_nested_joins_use_their_own_statement_columns()
    {
        var text = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Queries.sql")));
        Assert.Contains("    RETURN SELECT\n               item_id", text);
        Assert.Contains("\n           FROM dbo.items\n           WHERE owner_id", text);
        Assert.Contains("-- visible label\n    FROM dbo.labels AS l\n    INNER JOIN dbo.languages AS t\n        ON", text);
        Assert.Contains("\n) AS b\n    ON b.item_id", text);
    }

    [LocalProfilesTheory]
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

    [LocalProfilesTheory]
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

    [LocalProfilesTheory]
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

    [LocalProfilesTheory]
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

    [LocalProfilesFact]
    public void Nested_boolean_groups_keep_their_own_closing_lines_around_a_long_subquery()
    {
        const string prefix = "SELECT id FROM dbo.items WHERE flag = 1 AND (@id = id OR EXISTS ";
        const string shortQuery = "(SELECT 1 FROM dbo.staging AS s WHERE s.id = id AND s.is_active = 1));";
        Assert.Contains("AND (@id = id OR EXISTS " + shortQuery, Verify(prefix + shortQuery));

        var narrow = Profile.With(rules: Profile.Rules.With("layout.subqueryCompact",
            RuleValue.FromThreshold(new ThresholdRule(true, 55))));
        AssertExpanded(Verify(prefix + shortQuery, narrow));
        AssertExpanded(Verify(prefix + "(SELECT 1 FROM dbo.staging AS s WHERE s.id = id AND s.is_active = 1 "
            + "AND s.source_system_id = @source_system_id AND s.valid_from <= @effective_date "
            + "AND s.valid_to > @effective_date));"));
    }

    private static void AssertExpanded(string text)
    {
        Assert.Contains("AND\n    (\n        @id = id\n        OR EXISTS\n        (\n            SELECT", text);
        Assert.Contains("\n        )\n    );", text);
    }

    [LocalProfilesFact]
    public void Cte_after_a_leading_comma_keeps_the_with_anchor_and_protected_order_by()
    {
        const string region = "-- SQL Prompt formatting off\n    ORDER BY id\n    -- SQL Prompt formatting on";
        var text = Verify("WITH a AS (SELECT id FROM dbo.items)\n     , b AS\n(\n    SELECT TOP (1) id FROM a\n    "
            + region + "\n)\nSELECT id FROM b;");
        Assert.Contains(", b AS\n(\n    SELECT TOP (1)", text);
        Assert.Contains("\n    FROM a\n    " + region + "\n)", text);
    }

    [LocalProfilesFact]
    public void Short_conditional_calls_compact_the_inner_expression_and_close_together()
    {
        var text = Verify("SET @result = COALESCE(\n    @value,\n    IIF(\n        CHARINDEX('/', @path) > 0,"
            + "\n        LEFT(@path,\n            CHARINDEX('/', @path) - 1),\n        @fallback\n    ),\n    '');");
        Assert.Contains("IIF(CHARINDEX('/', @path) > 0, LEFT(@path, CHARINDEX('/', @path) - 1), @fallback)", text);
        Assert.Contains("IIF(CASE", Verify("SET @ok = IIF( CASE WHEN @id = 1 THEN 1 ELSE 0 END = 1, 1, 0);"));
    }

    [LocalProfilesFact]
    public void Parenthesized_parameters_and_empty_windows_do_not_leave_partial_pairs()
    {
        var keep = Profile.With(rules: Profile.Rules.With("syntax.keywordSpelling", RuleValue.FromBoolean(false))
            .With("syntax.omitParameterParentheses", RuleValue.FromBoolean(false)));
        var procedure = Verify("CREATE PROC dbo.p (\n    @name VARCHAR(20))\nAS\n    RETURN;", keep);
        Assert.Contains("dbo.p\n(\n    @name VARCHAR(20)\n)", procedure);
        Assert.Contains("OVER ()", Verify("SELECT SUM(price) OVER () -- total\nFROM dbo.items;"));
    }

    [LocalProfilesFact]
    public void Expanded_values_and_window_keep_paired_delimiters()
    {
        var values = Verify(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ProfileA", "Values.sql")));
        Assert.Contains("FROM\n(\n    VALUES\n        (1,", values);
        Assert.Contains("\n        , (2,", values);
        Assert.Contains("\n) AS v (id, label)", values);
        var options = Profile.With(rules: Profile.Rules
            .With("layout.windowFunctionSingleLine", RuleValue.FromBoolean(false))
            .With("layout.parenthesesCompact", RuleValue.FromThreshold(new ThresholdRule(false, 120)))
            .With("layout.dmlCompact", RuleValue.FromThreshold(new ThresholdRule(false, 100))));
        var window = Verify("SELECT ROW_NUMBER() OVER (PARTITION BY dept ORDER BY id) AS rn FROM dbo.items;", options);
        Assert.Contains("OVER\n(\n    PARTITION BY dept\n    ORDER BY id\n) AS rn", window);
        var rows = Verify("INSERT dbo.items (id, code) VALUES (1, 'a'), (2, 'b');", options);
        Assert.Contains("\n, (\n    2\n    , 'b'\n  );", rows);
    }

    [LocalProfilesTheory]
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

    [LocalProfilesFact]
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
        // These checks isolate layout and require an unchanged statement token stream.
        options = options.With(rules: options.Rules
            .With("syntax.wrapModuleBodies", RuleValue.FromBoolean(false))
            .With("syntax.wrapIfBranches", RuleValue.FromBoolean(false)));
        var first = formatter.Format(source, options, new FormatRequest());
        Assert.True(first.ParseSucceeded);
        Assert.DoesNotContain(first.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Error);
        Assert.DoesNotContain(first.Diagnostics, d => d.Code is "TSF3006" or "TSF3007");
        Assert.Equal(first.Text, formatter.Format(first.Text, options, new FormatRequest()).Text);
        var parser = new ScriptDomSqlParser();
        var expected = options.Rules.Get("syntax.explicitTransactions").Boolean
            ? source.Replace("ROLLBACK;", "ROLLBACK TRANSACTION;", StringComparison.OrdinalIgnoreCase) : source;
        Assert.Equal(Tokens(parser.Parse(expected, SqlDialectVersion.Auto)), Tokens(parser.Parse(first.Text, SqlDialectVersion.Auto)));
        return first.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Tokens(SqlParseResult p) => p.Tokens
        .Where(t => t.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile))
        .Select(t => t.TokenType is TSqlTokenType.AsciiStringLiteral or TSqlTokenType.UnicodeStringLiteral
            or TSqlTokenType.QuotedIdentifier or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment
            ? t.Text : t.Text.ToUpperInvariant());
}
