using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;

namespace TSqlFormatter.Core.Tests;

public sealed class SettingsPresentationTests
{
    [Fact]
    public void Formatting_shortcut_is_shown_once_across_editor_scopes()
    {
        Assert.Equal("Shift+Alt+F; Ctrl+K, Ctrl+F", SettingsPresentation.DisplayShortcut(new[]
        {
            "Text Editor::Shift+Alt+F", "Редактор SQL::Shift+Alt+F", "Global::shift+alt+f",
            "Ctrl+K, Ctrl+F", "Text Editor::"
        }));
        Assert.Equal("", SettingsPresentation.DisplayShortcut(Array.Empty<string>()));
    }

    [Theory]
    [InlineData("VisualStudio")]
    [InlineData("Ssms")]
    public void Adapters_expose_formatting_and_analysis_commands_and_reuse_editor_context(string adapter)
    {
        var document = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Menus", adapter + ".vsct"));
        System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/VisualStudio/2005-10-18/CommandTable";
        var menus = document.Descendants(ns + "Menu").ToArray();
        var menu = Assert.Single(menus, m => (string?)m.Attribute("id") == "menuSqlFormatter");
        Assert.Equal("menuSqlFormatter", (string?)menu.Attribute("id"));
        Assert.Equal("IDG_VS_MM_TOOLSADDINS", (string?)menu.Element(ns + "Parent")!.Attribute("id"));
        Assert.Equal("SQL Formatter", menu.Element(ns + "Strings")!.Element(ns + "ButtonText")!.Value);
        Assert.Contains(document.Descendants(ns + "Group"), g => (string?)g.Element(ns + "Parent")!.Attribute("id") == "IDM_VS_CTXT_CODEWIN");
        var buttons = document.Descendants(ns + "Button").ToArray();
        var bindings = document.Descendants(ns + "KeyBinding").ToArray();
        bool ssms = adapter == "Ssms";
        Assert.Equal(ssms ? 7 : 1, bindings.Length);
        if (ssms)
        {
            var quick = new Dictionary<string, string>
            {
                ["cmdSelectStatement"] = "S", ["cmdPreviousStatement"] = "B", ["cmdNextStatement"] = "N",
                ["cmdMatchPair"] = "M", ["cmdQualifyNames"] = "Q"
            };
            foreach (var item in quick)
            {
                var shortcut = Assert.Single(bindings, b => (string?)b.Attribute("id") == item.Key);
                Assert.Equal("GUID_TextEditorFactory", (string?)shortcut.Attribute("editor"));
                Assert.Equal("Ctrl Shift Alt", (string?)shortcut.Attribute("mod1"));
                Assert.Equal(item.Value, (string?)shortcut.Attribute("key1"));
            }
            Assert.Distinct(bindings.Select(b => ((string?)b.Attribute("editor"),
                (string?)b.Attribute("mod1"), (string?)b.Attribute("key1"))));
            Assert.Equal(6, buttons.Count(b => (string?)b.Element(ns + "Parent")?.Attribute("id") == "grpQuickEditor"));
            Assert.Equal(8, buttons.Count(b => (string?)b.Element(ns + "Parent")?.Attribute("id") == "grpQuickSurround"));
            foreach (var paste in new[] { "cmdPasteNotIn", "cmdPasteValues", "cmdPasteTempTable" })
                Assert.Contains(buttons, b => (string?)b.Attribute("id") == paste);
            var picker = Assert.Single(buttons, b => (string?)b.Attribute("id") == "cmdPickColumns");
            Assert.Equal("SQLFormatter.ColumnPicker", (string?)picker.Element(ns + "Strings")!.Element(ns + "CanonicalName"));
            var refresh = Assert.Single(bindings, b => (string?)b.Attribute("id") == "cmdRefreshMetadata");
            Assert.Equal("GUID_TextEditorFactory", (string?)refresh.Attribute("editor"));
            Assert.Equal("D", (string?)refresh.Attribute("key1"));
            Assert.Equal("Ctrl Shift", (string?)refresh.Attribute("mod1"));
            Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdRefreshMetadata" &&
                (string?)b.Element(ns + "Parent")!.Attribute("id") == "grpSqlFormatter");
        }
        var binding = Assert.Single(bindings, b => (string?)b.Attribute("id") == "cmdFormatDocument");
        Assert.Equal("guidCommandSet", (string?)binding.Attribute("guid"));
        Assert.Equal("cmdFormatDocument", (string?)binding.Attribute("id"));
        Assert.Equal("GUID_TextEditorFactory", (string?)binding.Attribute("editor"));
        Assert.Equal("F", (string?)binding.Attribute("key1"));
        Assert.Equal("Shift Alt", (string?)binding.Attribute("mod1"));
        Assert.Equal(ssms ? 43 : 24, buttons.Length);
        var save = Assert.Single(menus, m => (string?)m.Attribute("id") == "menuSaveResults");
        Assert.Equal("grpResultGrid", (string?)save.Element(ns + "Parent")!.Attribute("id"));
        var grid = Assert.Single(document.Descendants(ns + "Group"), g => (string?)g.Attribute("id") == "grpResultGrid");
        Assert.Equal("menuResultGrid", (string?)grid.Element(ns + "Parent")!.Attribute("id"));
        Assert.Equal(new[] { "cmdSaveExcel", "cmdSaveJson", "cmdSaveXml" }, buttons
            .Where(b => (string?)b.Element(ns + "Parent")?.Attribute("id") == "grpResultFormats")
            .Select(b => (string?)b.Attribute("id")));
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdCheckDangerousCommands");
        var menuGroups = document.Descendants(ns + "Group").Where(g =>
            (string?)g.Element(ns + "Parent")?.Attribute("id") == "menuSqlFormatter").ToArray();
        var groups = ssms ? new[] { "grpSqlFormatter", "grpQuickRoot", "grpSettings" } : new[] { "grpSqlFormatter", "grpSettings" };
        Assert.Equal(groups, menuGroups.Select(g => (string?)g.Attribute("id")));
        var priorities = menuGroups.Select(g => (string)g.Attribute("priority")!).ToArray();
        Assert.Equal(priorities.OrderBy(p => p, StringComparer.Ordinal), priorities);
        var settings = Assert.Single(buttons, b => (string?)b.Element(ns + "Parent")?.Attribute("id") == "grpSettings");
        Assert.Equal("cmdSettings", (string?)settings.Attribute("id"));
        Assert.Equal(ssms ? 22 : 17, buttons.Count(b => (string?)b.Element(ns + "Parent")?.Attribute("id") == "grpSqlFormatter"));
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdFormatDocument");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdFormatProtectedRegion"
            && (string?)b.Element(ns + "Parent")!.Attribute("id") == "grpSqlFormatter");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdAnalyzeDocument");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdClearAnalysisMarkers");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdInsertSnippet");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdRenameSymbol");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdShowOutline");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdGoToDeclaration");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdConvertInsertToUpdate");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdConvertValuesToUnion");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdConvertExecReturnCode");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdGenerateCrud");
        Assert.Contains(buttons, b => (string?)b.Attribute("id") == "cmdRestoreFromHistory");
        var placements = document.Descendants(ns + "CommandPlacement").ToArray();
        Assert.Equal(ssms ? 11 : 10, placements.Length);
        if (ssms)
            Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdPickColumns" &&
                (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        foreach (string name in new[] { "cmdPasteResultsAsIn", "cmdGenerateResultsInsert", "cmdClipboardStatistics" })
        {
            Assert.Contains(buttons, b => (string?)b.Attribute("id") == name);
            Assert.Contains(placements, p => (string?)p.Attribute("id") == name &&
                (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        }
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdCheckDangerousCommands"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdFormatDocument"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdAnalyzeDocument"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdInsertSnippet"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdRenameSymbol"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdGoToDeclaration"
            && (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpContext");
        foreach (var (id, groupId, parentId, label) in new[] {
            ("cmdFormatExplorerFile", "grpExplorerFile", "IDM_VS_CTXT_ITEMNODE", "Format this file"),
            ("cmdFormatExplorerFolder", "grpExplorerFolder", "IDM_VS_CTXT_FOLDERNODE", "Format all files in this folder"),
            ("cmdFormatExplorerProject", "grpExplorerProject", "IDM_VS_CTXT_PROJNODE", "Format all files in this project") })
        {
            var group = Assert.Single(document.Descendants(ns + "Group"), g => (string?)g.Attribute("id") == groupId);
            Assert.Equal(parentId, (string?)group.Element(ns + "Parent")!.Attribute("id"));
            var button = Assert.Single(buttons, b => (string?)b.Element(ns + "Parent")!.Attribute("id") == groupId);
            Assert.Equal(id, (string?)button.Attribute("id"));
            Assert.Equal(label, button.Element(ns + "Strings")!.Element(ns + "ButtonText")!.Value);
            Assert.Contains(button.Elements(ns + "CommandFlag"), flag => flag.Value == "DynamicVisibility");
        }
        Assert.Contains(document.Descendants(ns + "Group"), g => (string?)g.Attribute("id") == "grpExplorerSolutionFolder" &&
            (string?)g.Element(ns + "Parent")!.Attribute("id") == "IDM_VS_CTXT_SOLNFOLDER");
        Assert.Contains(placements, p => (string?)p.Attribute("id") == "cmdFormatExplorerFolder" &&
            (string?)p.Element(ns + "Parent")!.Attribute("id") == "grpExplorerSolutionFolder");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Navigation_has_one_page_level_and_keeps_details_accessible(bool russian)
    {
        var model = new SettingsEditorModel(); var presentation = new SettingsPresentation(russian);
        var pages = model.Fields.GroupBy(presentation.PageId).ToArray();
        Assert.Equal(12, pages.Length);
        Assert.Equal(4, pages.Select(p => p.Key.Split('.')[0]).Distinct().Count());
        Assert.Equal(model.Fields.Count, pages.Sum(g => g.Count()));
        Assert.Contains(pages.Single(p => p.Key == "global.basics"), f => f.Id == "indent.size");
        Assert.Contains(pages.Single(p => p.Key == "global.basics"), f => f.Id == "indent.style");
        Assert.Contains(pages.Single(p => p.Key == "schema.routinesTriggers"), f => f.Id == "rules.execute.parameters.stackList");
        Assert.True(pages.Single(p => p.Key == "schema.routinesTriggers").Select(presentation.SectionId).Distinct().Count() > 1);
        foreach (var field in model.Fields)
        {
            Assert.Equal(2, presentation.PagePath(field).Count);
            Assert.InRange(presentation.PageOrder(field), 0, 11);
            Assert.NotEmpty(presentation.PageTitle(field)); Assert.NotEmpty(presentation.PageFieldLabel(field));
            Assert.NotEmpty(presentation.SectionTitle(field));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_field_and_choice_has_a_human_label_and_a_category(bool russian)
    {
        var presentation = new SettingsPresentation(russian);
        var model = new SettingsEditorModel();
        foreach (var field in model.Fields)
        {
            Assert.NotEmpty(presentation.Path(field));
            Assert.NotEmpty(presentation.Title(field));
            Assert.NotEmpty(presentation.FieldLabel(field));
            Assert.DoesNotContain("rules.", presentation.Context(field));
            Assert.NotEmpty(presentation.Describe(model, field));
            foreach (string choice in field.Choices)
                Assert.NotEmpty(presentation.ChoiceLabel(choice));
        }
        foreach (var profile in new UserProfileStore().AvailableProfiles)
            Assert.NotEmpty(presentation.ProfileName(profile));
        Assert.Equal(5, new UserProfileStore().AvailableProfiles.Count);
    }

    [Fact]
    public void Search_uses_human_context_multiple_words_and_technical_aliases()
    {
        var model = new SettingsEditorModel();
        var presentation = new SettingsPresentation();
        Assert.Contains(presentation.Find(model, "EXEC вертикально"), f => f.RuleKey == "execute.parameters.stackList");
        Assert.Contains(presentation.Find(model, "СМЕЩЕНИЕ метки"), f => f.Id == "rules.labels.indent.offset");
        Assert.Single(presentation.Find(model, "rules.execute.parameters.stackList"));
        Assert.Empty(presentation.Find(model, "несуществующая настройка"));
        Assert.Equal(model.Fields.Count, presentation.Find(model, "").Count());
        var indent = model.Fields.Where(f => f.RuleKey == "execute.parameters.listIndent").ToArray();
        Assert.Equal(5, indent.Length);
        Assert.Single(indent.Select(presentation.GroupId).Distinct());
        Assert.Contains("наследование SELECT", presentation.Describe(model, model.Fields.First(f => f.Id == "rules.subquery.list.indent.offset")));
    }

    [Fact]
    public void Every_bundled_example_parses_and_produces_a_preview()
    {
        var presentation = new SettingsPresentation();
        var groups = new SettingsEditorModel().Fields.GroupBy(presentation.Example);
        foreach (var group in groups)
        {
            var preview = SettingsPreview.Format(group.Key, FormattingOptions.Default);
            Assert.NotNull(preview.Result);
            Assert.True(preview.Result.ParseSucceeded, group.First().Id + ": " + string.Join("; ", preview.Result.Diagnostics.Select(d => d.Message)));
            Assert.DoesNotContain(preview.Result.Diagnostics, d => d.Severity == FormatterDiagnosticSeverity.Error);
        }
    }

    [Theory]
    [InlineData("builtin:Compact")]
    [InlineData("native:ReadableVertical")]
    [InlineData("user:Рабочий")]
    public void Default_profile_survives_roundtrip_and_resolves_the_saved_snapshot(string id)
    {
        var store = new UserProfileStore();
        var model = new SettingsEditorModel();
        model.Set("rules.execute.parameters.stackList", "on");
        model.Set("alignment.setAssignments", true);
        store.Save("Рабочий", model.Options);
        store.SetDefault(id.ToUpperInvariant());
        Assert.Equal(id, store.DefaultProfileId);
        var restored = UserProfileStore.Deserialize(store.Serialize());
        Assert.Equal(id, restored.DefaultProfileId);
        Assert.Equal(new SettingsEditorModel(store.ResolveDefault(FormattingOptions.Default)).Export(),
            new SettingsEditorModel(restored.ResolveDefault(FormattingOptions.Default)).Export());
        restored.SetDefault(null);
        Assert.Same(FormattingOptions.Default, restored.ResolveDefault(FormattingOptions.Default));
        Assert.Equal(id, store.DefaultProfileId); // Cancel can discard the independently deserialized draft.
        Assert.IsType<JArray>(JToken.Parse(restored.Serialize()));
    }

    [Fact]
    public void Old_profile_arrays_and_names_colliding_with_builtin_ids_remain_supported()
    {
        var store = new UserProfileStore();
        store.Save("Compact", FormattingOptions.Default);
        string old = store.Serialize();
        Assert.IsType<JArray>(JToken.Parse(old));
        var restored = UserProfileStore.Deserialize(old);
        Assert.Null(restored.DefaultProfileId);
        Assert.Equal(2, restored.AvailableProfiles.Count(p => p.Name == "Compact"));
        restored.SetDefault("user:Compact");
        Assert.Same(restored.Get("Compact"), restored.ResolveDefault(FormattingOptions.Default));
        restored.Save("COMPACT", NativeFormattingPresets.Profiles[0].Options, replace: true);
        Assert.Same(restored.Get("Compact"), restored.ResolveDefault(FormattingOptions.Default));
    }

    [Fact]
    public void Invalid_default_references_and_malformed_envelopes_are_rejected()
    {
        var store = new UserProfileStore();
        store.SetDefault("builtin:Default");
        Assert.Throws<ArgumentException>(() => store.SetDefault("user:missing"));
        Assert.Equal("builtin:Default", store.DefaultProfileId);
        Assert.Throws<ArgumentException>(() => UserProfileStore.Deserialize("{\"version\":1,\"profiles\":[],\"defaultProfile\":\"user:missing\"}"));
        Assert.Throws<JsonSerializationException>(() => UserProfileStore.Deserialize("{\"version\":2,\"profiles\":[],\"defaultProfile\":\"builtin:Default\"}"));
        Assert.Throws<JsonSerializationException>(() => UserProfileStore.Deserialize("{\"version\":1,\"profiles\":[],\"defaultProfile\":null}"));
        Assert.Throws<JsonReaderException>(() => UserProfileStore.Deserialize("{\"version\":1,\"version\":1,\"profiles\":[],\"defaultProfile\":\"builtin:Default\"}"));
    }
}
