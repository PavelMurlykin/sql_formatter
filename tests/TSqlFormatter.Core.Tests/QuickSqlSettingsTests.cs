using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Metadata;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Core.Tests;

public sealed class QuickSqlSettingsTests
{
    [Fact]
    public void Settings_exported_by_1_0_11_survives_import_save_and_restart()
    {
        // Keep the fixture independent of the current serializer and its defaults.
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "quick-sql-1.0.11.json"));
        var source = SnippetStore.BuiltIn;
        var imported = QuickSqlExchange.Import(json, source, () => throw new InvalidOperationException());
        var saved = QuickSqlSettings.FromStorage(imported.Serialize(), _ => { });
        var shortcuts = new SnippetShortcuts(saved.Available(source), saved.IgnoreCase);

        Assert.True(saved.ExpandOnSpace);
        Assert.Equal(0, saved.CacheMinutes);
        Assert.Equal("sales.Invoice.ClientId = sales.Client.Id", saved.JoinRules);
        Assert.Equal("Ctrl+Alt+J", saved.Keys["02C1"]);
        Assert.False(shortcuts.TryFind("ssf", 3, out _, out _));
        Assert.False(shortcuts.TryFind("star", 4, out _, out _));
        Assert.True(shortcuts.TryFind("sum_q9", 6, out _, out var body));
        Assert.Equal("SELECT SUM(Amount) FROM sales.Invoice;", body);
        string exported = QuickSqlExchange.Export(saved, source);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(json), System.Text.Json.Nodes.JsonNode.Parse(exported)));
    }

    [Fact]
    public void Shortcut_reset_matches_the_registered_ssms_commands()
    {
        var menu = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Menus", "Ssms.vsct"));
        var ns = menu.Root!.Name.Namespace;
        var symbols = menu.Descendants(ns + "IDSymbol");
        var bindings = menu.Descendants(ns + "KeyBinding");

        Assert.Equal(17, QuickSqlKeys.Commands.Select(command => command.Id).Distinct().Count());
        foreach (var command in QuickSqlKeys.Commands)
        {
            var symbol = Assert.Single(symbols, node => (string?)node.Attribute("value") == "0x" + command.Code);
            string id = symbol.Attribute("name")!.Value;
            Assert.Contains(menu.Descendants(ns + "Button"), node => (string?)node.Attribute("id") == id);
            var keys = bindings.Where(node => (string?)node.Attribute("id") == id).ToArray();
            if (command.Default.Length == 0)
            {
                Assert.Empty(keys);
                continue;
            }

            var key = Assert.Single(keys);
            string modifiers = key.Attribute("mod1")!.Value.Replace(' ', '+');
            Assert.Equal(command.Default, QuickSqlKeys.Normalize(modifiers + "+" + key.Attribute("key1")!.Value));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{broken draft")]
    public void Upgrade_from_general_retains_disabled_catalog_and_user_mappings(string? saved)
    {
        const string rule = "dbo.Tasks.AssigneeId = dbo.People.Id";
        var migrated = QuickSqlSettings.FromStorage(saved, flags =>
        {
            flags.QuickSql = false;
            flags.QuickSqlCatalog = false;
            flags.DeclareInputs = true;
            flags.AutoJoin = false;
            flags.JoinRules = rule;
        });
        Assert.False(migrated.QuickSql || migrated.QuickSqlCatalog || migrated.AutoJoin);
        Assert.True(migrated.DeclareInputs && migrated.NavigateFields);
        Assert.Equal(rule, migrated.JoinRules);
        Assert.Equal(migrated.Serialize(), QuickSqlSettings.Parse(migrated.Serialize()).Serialize());
    }

    [Fact]
    public void General_edit_after_reload_preserves_the_new_properties()
    {
        var old = Example();
        var resolved = QuickSqlSettings.FromStorage(old.Serialize(), t => t.JoinRules = "");
        Assert.Equal("", resolved.JoinRules);
        Assert.Equal(old.CacheMinutes, resolved.CacheMinutes);
        Assert.Equal(old.Keys, resolved.Keys);
        Assert.Equal(old.Templates[0].Body, resolved.Templates[0].Body);
    }

    [Theory]
    [InlineData(@"{""Version"":1,""QuickSqlCatalog"":1}")]
    [InlineData(@"{""Version"":1,""ExpandOnTab"":""false""}")]
    [InlineData(@"{""Version"":1,""TimeoutSeconds"":0.85}")]
    [InlineData(@"{""Version"":1,""Keys"":{""02C1"":1}}")]
    [InlineData(@"{""Version"":1,""Templates"":[{""Original"":""a"",""Shortcut"":""a"",""Name"":""a"",""Body"":""SELECT 1"",""Aliases"":[true]}]}")]
    public void Type_coercion_cannot_switch_options_in_an_import(string json) =>
        Assert.Throws<ArgumentException>(() => QuickSqlSettings.Parse(json));

    [Fact]
    public void Key_conflict_matches_an_editor_chord_prefix_even_if_modifier_order_differs()
    {
        var options = new QuickSqlSettings();
        options.Keys["02C1"] = "Ctrl+Alt+J";
        Assert.Throws<ArgumentException>(() => options.Validate("alt+ctrl+j, Alt+K"));
        options.Validate("Ctrl+Alt+K, Alt+J");
    }

    [Fact]
    public void The_effective_catalog_applies_disabled_aliases_and_case_rules()
    {
        var model = new QuickSqlSettings { IgnoreCase = false };
        var library = new QuickSnippetLibrary(SnippetStore.BuiltIn, model);
        var row = library.Add("Список");
        row.Shortcut = "FooSQL";
        row.Body = "SELECT 29;";
        row.Aliases = new[] { "FooLink" };
        library.SaveTo(model);
        QuickSql? Plan(string sql) => QuickSql.Plan(sql, sql.Length, default,
            new SnippetShortcuts(model.Available(SnippetStore.BuiltIn), model.IgnoreCase));
        Assert.Equal("SELECT 29;", Plan("FooLink")?.SnippetBody);
        Assert.Null(Plan("foolink"));
        Assert.Null(Plan("-- FooSQL"));
        Assert.Null(Plan("SELECT t.FooSQL"));
        model.IgnoreCase = true;
        Assert.Equal("SELECT 29;", Plan("foosql")?.SnippetBody);
        model.Templates[0].Enabled = false;
        Assert.Null(Plan("FooLink"));
    }

    [Fact]
    public async Task Changing_the_metadata_lifetime_invalidates_old_reads_and_zero_disables_cache_hits()
    {
        var cache = new MetadataCache();
        var initial = cache.Generation;
        Task<(DatabaseCatalog Value, bool Hit)> Read() =>
            cache.GetAsync("one", cache.Generation, false, _ => true,
                _ => Task.FromResult(new DatabaseCatalog(new(), new(), new(), new(), new(), new(), new(), new(), new())), default);
        Assert.False((await Read()).Hit);
        Assert.True((await Read()).Hit);
        cache.Minutes = 0;
        Assert.Throws<OperationCanceledException>(() => cache.Check(initial));
        Assert.False((await Read()).Hit);
        Assert.False((await Read()).Hit);
        cache.Minutes = 15;
        Assert.False((await Read()).Hit);
        Assert.True((await Read()).Hit);
    }

    private static QuickSqlSettings Example()
    {
        var settings = new QuickSqlSettings
        {
            DataSnippets = !new QuickSqlSettings().DataSnippets,
            QuickSql = !new QuickSqlSettings().QuickSql,
            QuickSqlCatalog = !new QuickSqlSettings().QuickSqlCatalog,
            SurroundSelection = !new QuickSqlSettings().SurroundSelection,
            GenerateCommands = !new QuickSqlSettings().GenerateCommands,
            GenerateGroupBy = !new QuickSqlSettings().GenerateGroupBy,
            CommandTypes = !new QuickSqlSettings().CommandTypes,
            DeclareInputs = !new QuickSqlSettings().DeclareInputs,
            SuggestJoins = !new QuickSqlSettings().SuggestJoins,
            JoinByName = !new QuickSqlSettings().JoinByName,
            ExpandOnTab = !new QuickSqlSettings().ExpandOnTab,
            ExpandOnSpace = !new QuickSqlSettings().ExpandOnSpace,
            IgnoreCase = !new QuickSqlSettings().IgnoreCase,
            FormatTemplates = !new QuickSqlSettings().FormatTemplates,
            NavigateFields = !new QuickSqlSettings().NavigateFields,
            ExpandStars = !new QuickSqlSettings().ExpandStars,
            ColumnPrefixes = !new QuickSqlSettings().ColumnPrefixes,
            PickColumns = !new QuickSqlSettings().PickColumns,
            AutoJoin = !new QuickSqlSettings().AutoJoin,
            CacheMinutes = 21, TimeoutSeconds = 12, ColumnLayout = "Stack",
            JoinRules = "dbo.[Order].ClientId = dbo.Client.Id AND dbo.[Order].Tenant = dbo.Client.Tenant"
        };
        settings.Keys["02C1"] = "Ctrl+Alt+J";
        var library = new QuickSnippetLibrary(SnippetStore.BuiltIn, settings);
        var row = library.Add("Заказы");
        row.Shortcut = "orders9";
        row.Body = "SELECT N'Проверка', $id$ AS Id;\n-- $cursor$";
        row.Category = "Personal";
        row.Aliases = new[] { "other9", "third9" };
        library.SaveTo(settings);
        return settings;
    }

    [Fact]
    public void Defaults_match_the_previous_release_and_explicit_legacy_values_win()
    {
        var options = QuickSqlSettings.Parse("{\"Version\":1,\"QuickSqlCatalog\":false,\"DataSnippets\":true,\"SuggestJoins\":false}");
        Assert.False(options.QuickSqlCatalog);
        Assert.True(options.DataSnippets);
        Assert.False(options.SuggestJoins);
        Assert.True(options.ExpandOnTab && options.IgnoreCase && options.FormatTemplates && options.NavigateFields);
        Assert.False(options.ExpandOnSpace || options.SurroundSelection || options.PickColumns);
        Assert.True(options.ExpandStars && options.ColumnPrefixes && options.AutoJoin);
        Assert.Equal(2, options.CacheMinutes);
        Assert.Equal(8, options.TimeoutSeconds);
        Assert.Equal("Profile", options.ColumnLayout);
    }

    [Fact]
    public void Deep_draft_and_round_trip_cover_every_switch()
    {
        var options = Example();
        string json = options.Serialize();
        var copy = options.Copy();
        Assert.Equal(json, copy.Serialize());
        copy.Keys.Clear();
        copy.Templates[0].Aliases[0] = "changed";
        Assert.Equal(json, options.Serialize());
        Assert.Equal(json, QuickSqlSettings.Parse(json).Serialize());
        Assert.Equal(json, QuickSqlExchange.Import(QuickSqlExchange.Export(options, SnippetStore.BuiltIn),
            SnippetStore.BuiltIn, () => throw new InvalidOperationException()).Serialize());
    }

    [Fact]
    public void Changes_to_primary_and_alias_affect_both_picker_and_Tab()
    {
        var settings = new QuickSqlSettings();
        var library = new QuickSnippetLibrary(SnippetStore.BuiltIn, settings);
        var sample = library.Visible.First(r => r.Aliases.Length > 0 && !r.Category.Equals("Data"));
        var old = sample.Shortcut;
        sample.Shortcut = "Example9";
        sample.Aliases = new[] { "sample9" };
        sample.Body = "SELECT 923;";
        library.SaveTo(settings);
        Assert.Single(settings.Templates);
        var lookup = new SnippetShortcuts(settings.Available(SnippetStore.BuiltIn));
        Assert.False(lookup.TryFind(old, old.Length, out _, out _));
        Assert.True(lookup.TryFind("SAMPLE9", 7, out _, out var body));
        Assert.Equal(sample.Body, body);
        Assert.False(new SnippetShortcuts(settings.Available(SnippetStore.BuiltIn), false)
            .TryFind("EXAMPLE9", 8, out _, out _));
        sample.Enabled = false;
        library.SaveTo(settings);
        Assert.DoesNotContain(settings.Available(SnippetStore.BuiltIn), s => s.Name == sample.Name);
        library.Restore(sample);
        library.SaveTo(settings);
        Assert.Empty(settings.Templates);
        library.Delete(library.Visible.First(t => t.Shortcut == old));
        library.SaveTo(settings);
        Assert.DoesNotContain(settings.Available(SnippetStore.BuiltIn), x => x.Shortcut == old);
        Assert.Contains(SnippetStore.BuiltIn, x => x.Shortcut == old);
    }

    [Fact]
    public void Copy_requires_a_fresh_trigger_and_never_relaxes_data_protection()
    {
        var settings = new QuickSqlSettings();
        var library = new QuickSnippetLibrary(SnippetStore.BuiltIn, settings);
        var sql = library.Visible.First(t => t.Category == "Data");
        var copy = library.Add("Copy", sql);
        Assert.Equal(sql.Body, copy.Body);
        Assert.Empty(copy.Aliases);
        Assert.Throws<ArgumentException>(() => library.SaveTo(settings));
        copy.Shortcut = "custom9";
        library.SaveTo(settings);
        Assert.DoesNotContain(settings.Available(SnippetStore.BuiltIn), s => s.Shortcut == "custom9");
        settings.DataSnippets = true;
        Assert.Contains(settings.Available(SnippetStore.BuiltIn), s => s.Shortcut == "custom9");
        sql.Category = "Custom";
        Assert.Throws<ArgumentException>(() => library.SaveTo(settings));
    }

    [Theory]
    [InlineData("INCL")]
    [InlineData("nincl")]
    [InlineData("inscl")]
    [InlineData("VALCL")]
    [InlineData("ttcl")]
    [InlineData("not valid")]
    [InlineData("9abc")]
    public void Rejects_reserved_shortcuts_and_unreachable_aliases(string collision)
    {
        var s = Example();
        s.Templates[0].Aliases = new[] { collision };
        Assert.Throws<ArgumentException>(() => new QuickSnippetLibrary(SnippetStore.BuiltIn, s).SaveTo(s));
    }

    [Fact]
    public void An_alias_is_unique_in_the_active_library()
    {
        var draft = Example();
        draft.Templates[0].Aliases = new[] { SnippetStore.BuiltIn.First(s => s.Aliases.Count > 0).Aliases[0].ToUpperInvariant() };
        Assert.Throws<ArgumentException>(() => new QuickSnippetLibrary(SnippetStore.BuiltIn, draft).Validate(true));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Version\":0}")]
    [InlineData("{\"Version\":2}")]
    [InlineData("{\"Version\":1,\"Version\":1}")]
    [InlineData("{\"Version\":1,\"CacheMinutes\":-1}")]
    [InlineData("{\"Version\":1,\"TimeoutSeconds\":61}")]
    [InlineData("{\"Version\":1,\"Keys\":null}")]
    [InlineData("{\"Version\":1,\"ColumnLayout\":\"unknown\"}")]
    [InlineData("{\"Version\":1,\"Templates\":[null]}")]
    [InlineData("{\"Version\":1,\"Templates\":[{\"Original\":\"s\",\"Body\":\"\",\"Name\":\"abc\"}]}")]
    [InlineData("{\"Version\":1,\"OtherSetting\":true}")]
    [InlineData("{\"Version\":1} {}")]
    [InlineData("null")]
    public void Rejects_invalid_profiles_before_apply(string json) =>
        Assert.Throws<ArgumentException>(() => QuickSqlSettings.Parse(json));

    [Fact]
    public void Json_library_import_is_atomic_and_preserves_other_sections()
    {
        var saved = Example();
        string json = saved.Serialize();
        var updated = QuickSqlExchange.Import("[{\"name\":\"Test\",\"shortcut\":\"probe9\",\"body\":\"SELECT 8;\"}]",
            SnippetStore.BuiltIn, () => saved);
        Assert.Equal(2, updated.Templates.Count);
        Assert.Equal(saved.CacheMinutes, updated.CacheMinutes);
        Assert.Equal(json, saved.Serialize());
        Assert.Throws<ArgumentException>(() => QuickSqlExchange.Import("{\"broken\":true}", SnippetStore.BuiltIn, () => saved));
        Assert.Equal(json, saved.Serialize());
    }

    [Fact]
    public void Transfer_includes_personal_snippets_without_file_names_and_preserves_picker_only_items()
    {
        var profile = new QuickSqlSettings();
        var library = SnippetStore.BuiltIn.Concat(new[] { new SqlSnippet("Greeting", "hello9", "SELECT 1;"),
            new SqlSnippet("Picker template", "", "SELECT 2;") }).ToArray();
        string json = QuickSqlExchange.Export(profile, library);
        Assert.Empty(profile.Templates);
        var copy = QuickSqlSettings.Parse(json);
        Assert.Contains(copy.Available(SnippetStore.BuiltIn), x => x.Shortcut == "hello9");
        Assert.Contains(copy.Available(SnippetStore.BuiltIn), x => x.Name == "Picker template");
    }

    [Theory]
    [InlineData("Tab")]
    [InlineData("Enter")]
    [InlineData("Ctrl+Shift+Alt+Tab")]
    [InlineData("Shift+X")]
    [InlineData("x")]
    [InlineData("Ctrl+A+A")]
    [InlineData("Ctrl+Ctrl+K")]
    [InlineData("Ctrl+Alt+F29")]
    public void Key_capture_rejects_input_keys_and_malformed_chords(string key) =>
        Assert.Throws<ArgumentException>(() => QuickSqlKeys.Normalize(key));

    [Fact]
    public void Command_conflicts_include_existing_shortcuts_and_formatting()
    {
        var model = new QuickSqlSettings();
        QuickSqlKeys.Validate(model.Keys, "Shift+Alt+F");
        model.Keys["02C0"] = "Shift+Alt+Ctrl+n";
        Assert.Throws<ArgumentException>(() => model.Validate());
        model.Keys["02C0"] = "alt+ctrl+J";
        Assert.Throws<ArgumentException>(() => model.Validate("Ctrl+Alt+J"));
        model.Keys["02C0"] = "";
        model.Validate("Ctrl+Alt+J");
        model.Keys["FFFF"] = "Ctrl+1";
        Assert.Throws<ArgumentException>(() => model.Validate());
    }

    [Fact]
    public void Join_mapping_reports_the_line_in_the_actual_draft()
    {
        var s = Example();
        s.JoinRules += "\n\nA.Id = B.Id";
        Assert.Contains("3", Assert.Throws<ArgumentException>(() => s.Validate()).Message);
    }
}
