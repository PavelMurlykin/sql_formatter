using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.SettingsUiSmoke;
internal static class Program
{
    private static void VerifyQuick(FullSettingsControl editor, SettingsAppearance theme, bool english, bool dark)
    {
        IEnumerable<Control> All(Control root)
        {
            yield return root;
            foreach (Control child in root.Controls)
                foreach (var nested in All(child)) yield return nested;
        }
        void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }
        using (var clipboard = new QueryResultsOptionsWindow(ClipboardResultKind.In, 2, 1))
        {
            string expected = english ? "Clipboard TSV — rows 2, columns 1." : "Буфер TSV: строк 2, столбцов 1.";
            Check(All(clipboard).OfType<Label>().Any(label => label.Text == expected), "Single-column IN preview");
        }
        var tabs = All(editor).OfType<SettingsTabControl>().First();
        Check(tabs.TabPages.Count == 3, "Shared page changed");
        var source = new QuickSqlSettings { JoinRules = "dbo.Orders.UserId = dbo.Users.Id" };
        editor.LoadQuick(source, () => SnippetStore.BuiltIn);
        editor.ApplyAppearance(theme);
        var quick = editor.QuickPage!;
        var controls = All(quick).ToArray();
        Check(tabs.TabPages.Count == 4 && tabs.TabPages[3].Text == (english ? "Quick SQL" : "Быстрый ввод"), "Fourth tab");
        var nav = controls.OfType<ListBox>().Single(c => c.AccessibleName == "QuickSqlSections");
        var sections = english
            ? new[] { "General", "Snippets", "Column expansion", "JOIN conditions", "SQL generation", "Metadata", "Keyboard shortcuts" }
            : new[] { "Основные", "Сниппеты", "Раскрытие столбцов", "Условия JOIN", "Генерация запросов", "Метаданные", "Горячие клавиши" };
        Check(nav.Items.Cast<string>().SequenceEqual(sections), "Localized Quick SQL sections");
        Check(controls.OfType<DataGridView>().Single(c => c.AccessibleName == "SnippetLibrary").Rows.Count >= 100, "Library");
        Check(controls.Count(c => c.AccessibleName?.StartsWith("QuickKey.") == true) == QuickSqlKeys.Commands.Count, "Commands");
        var space = controls.OfType<CheckBox>().Single(c => c.AccessibleName == "Quick.ExpandOnSpace");
        Check(space.Text.Contains(english ? "Space" : "пробел") && !space.Checked, "Localized defaults");
        Check(space.ForeColor == theme.Foreground && nav.BackColor == theme.Input, "Theme");
        space.Checked = true;
        var changed = quick.ValidatedDraft("");
        Check(changed.ExpandOnSpace && !source.ExpandOnSpace && !quick.Original.ExpandOnSpace, "Draft isolation");
        var field = controls.OfType<TextBox>().Single(t => t.AccessibleName == "SnippetBody");
        var shortcut = controls.OfType<TextBox>().Single(t => t.AccessibleName == "SnippetShortcut");
        var key = shortcut.Text;
        Check(key.Length != 0, "Primary shortcut");
        field.Text = "SELECT N'Ω';";
        changed = quick.ValidatedDraft("");
        Check(changed.Templates.Count == 1 && changed.Templates.Single().Body == field.Text, "Edited template");
        var roundTrip = QuickSqlExchange.Export(changed, SnippetStore.BuiltIn);
        quick.LoadDraft(new QuickSqlSettings());
        quick.ImportText(roundTrip);
        Check(quick.ValidatedDraft("").ExpandOnSpace && !quick.Original.ExpandOnSpace, "Import and cancel");
        try { quick.ImportText("{\"Version\":777}"); throw new InvalidOperationException("Bad import accepted"); }
        catch (ArgumentException) { }
        Check(quick.ValidatedDraft("").Templates.Single().Shortcut == key, "Import lost draft");
        editor.LoadQuick(source, () => SnippetStore.BuiltIn);
        Check(tabs.TabPages.Count == 4 && !space.Checked && quick.ValidatedDraft("").Templates.Count == 0, "Reload");
        Console.WriteLine("PASS headless Quick SQL: " + (english ? "en" : "ru") + " / " + (dark ? "dark" : "light"));
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        bool english = args.Contains("--english"), dark = args.Contains("--dark");
        SettingsAppearance.Culture = CultureInfo.GetCultureInfo(english ? "en-US" : "ru-RU");
        using var editor = new FullSettingsControl(() => null);
        editor.LoadDraft(FormattingOptions.Default, new UserProfileStore(), true);
        var theme = dark ? new SettingsAppearance(Color.FromArgb(30, 30, 30), Color.FromArgb(220, 220, 220), Color.FromArgb(45, 45, 48), Color.FromArgb(0, 122, 204)) : SettingsAppearance.Light;
        using var window = new FormattingSettingsWindow(editor);
        theme.Apply(window); editor.ApplyAppearance(theme);
        // Instantiate and dispose the real controls without creating a visible desktop window.
        if (args.Contains("--quick-sql-headless"))
        {
            VerifyQuick(editor, theme, english, dark);
            return 0;
        }
        bool manual = !args.Contains("--verify"); int exitCode = 0;
        if (!manual)
        {
            window.StartPosition = FormStartPosition.Manual; window.Location = new Point(-2500, -2000);
            window.Shown += async (_, _) =>
            {
                try { await Verify(editor, window, english, dark); Console.WriteLine("Settings UI smoke passed: " + (english ? "en" : "ru") + "/" + (dark ? "dark" : "light")); }
                catch (Exception ex) { exitCode = 1; Console.Error.WriteLine(ex); }
                finally { window.Close(); }
            };
        }
        Application.Run(window); return exitCode;
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static async Task Verify(FullSettingsControl editor, Form window, bool english, bool dark)
    {
        var controls = Descendants(editor).ToArray();
        var search = controls.OfType<TextBox>().Single(c => c.AccessibleName == "SettingsSearch");
        var tree = controls.OfType<TreeView>().Single(); var tabs = controls.OfType<TabControl>().Single();
        var code = controls.OfType<RichTextBox>().Single(c => !c.ReadOnly); var result = controls.OfType<RichTextBox>().Single(c => c.ReadOnly);
        Button FormatButton() => Descendants(editor).OfType<Button>().Single(c => c.Text == (english ? "Format example" : "Форматировать пример"));
        Require(tabs.TabPages.Cast<TabPage>().Select(tab => tab.Text).SequenceEqual(english
            ? new[] { "General", "Formatting", "Analysis" } : new[] { "Общие", "Форматирование", "Анализ" }), "Settings tabs must be ordered and localized");
        Require(!Descendants(tabs.TabPages[0]).Any(c => c.AccessibleName == "analysis.enabled") &&
            Descendants(tabs.TabPages[2]).Any(c => c.AccessibleName == "analysis.enabled"), "Analysis must have its own tab");
        VerifyGeneralLayout(window, tabs.TabPages[0], english, dark);
        if (english) Require(!controls.Any(c => c.Text.Any(ch => ch >= 'А' && ch <= 'я')), "Russian text leaked into English settings");
        Require(code.BackColor.GetBrightness() < 0.5f == dark, "SQL preview theme mismatch");
        tabs.SelectedIndex = 1;
        for (int attempt = 0; attempt < 50 && result.Text.Length == 0; attempt++) await Task.Delay(100);
        Require(result.Text.Contains("SELECT"), "Initial preview unavailable: " + result.Text);
        var headers = tree.Nodes.Cast<TreeNode>().ToArray(); var pages = headers.SelectMany(n => n.Nodes.Cast<TreeNode>()).ToArray();
        Require(headers.Length == 4 && pages.Length == 12 && pages.All(n => n.Nodes.Count == 0), "Navigation must have four groups and twelve pages at one child level");
        Require(headers.All(n => n.NodeFont?.Bold == true) && tree.ItemHeight >= 36 && tree.Indent >= 22, "Group headings and navigation spacing are missing");
        VerifyFormattingLayout(window, tabs.TabPages[1], tree, pages);
        tree.SelectedNode = pages[0];
        Require(pages.SelectMany(n => (SettingsField[])n.Tag).Select(f => f.Id).Distinct().Count() == editor.Model.Fields.Count, "Compact navigation lost settings");
        Require(tree.SelectedNode?.Tag is SettingsField[] general && general.Any(f => f.Id == "indent.style") && general.Any(f => f.Id == "indent.size"), "Indent style and size must share a general page");
        var indent = Descendants(editor).OfType<NumericUpDown>().Single(c => c.AccessibleName == "indent.size");
        Require(indent.Maximum == 10, "Indent size must be capped at ten spaces");
        const string concatId = "rules.layout.concatSingleLine", windowId = "rules.layout.windowFunctionSingleLine";
        search.Text = "CONCAT";
        var concat = Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == concatId);
        var windowRule = Descendants(editor).OfType<CheckBox>().Single(c => c.AccessibleName == windowId);
        var help = Descendants(editor).OfType<Label>().Single(c => c.AccessibleName == "Help:singleLineFunctions");
        Require(concat.SelectedIndex == 0 && !windowRule.Checked, "Single-line preferences must default to the existing layout");
        Require(concat.Items.Count == 3 && concat.Items[1].ToString() == (english ? "When logging errors" : "При логировании ошибок")
            && windowRule.Text == (english ? "Keep window functions on one line (OVER)" : "Оконные функции в одну строку (OVER)"),
            "Single-line preferences not localized");
        Require(help.Text.Contains(english ? "width" : "ширину") && help.Text.Contains("CATCH") && help.Text.Contains("OVER"), "Single-line help missing");
        concat.SelectedIndex = 1;
        Require(code.Text.Contains("ERROR_MESSAGE()") && !windowRule.Checked, "CONCAT example or independent defaults missing");
        bool HasCompactMessage() => result.Lines.Any(line => line.Contains("CONCAT(") && line.Contains("ERROR_MESSAGE()"));
        for (int attempt = 0; attempt < 50 && !HasCompactMessage(); attempt++) await Task.Delay(100);
        Require(HasCompactMessage(), "The error logging preview must keep the entire CONCAT on one line");
        Capture(window, english, dark, "concat");
        windowRule.Checked = true;
        Require(code.Text.Contains("OVER (") && concat.SelectedIndex == 1, "Window example or CONCAT choice lost");
        bool HasCompactWindow() => result.Lines.Any(line => line.Contains("SUM(le.amount) OVER (PARTITION BY")
            && line.Contains("ORDER BY") && line.Contains("CURRENT ROW) AS running_total"));
        for (int attempt = 0; attempt < 50 && !HasCompactWindow(); attempt++) await Task.Delay(100);
        Require(HasCompactWindow(), "The entire window function must fit on one preview line");
        Capture(window, english, dark, "single-line");
        const string mergeId = "rules.layout.mergeConditionComments";
        search.Text = mergeId;
        var mergeComments = Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == mergeId);
        Require(mergeComments.SelectedIndex == 0 && mergeComments.Items.Count == 2 &&
            mergeComments.Items[0].ToString() == (english ? "Keep as written" : "Оставить как есть"),
            "Incorrect MERGE comment default or localization");
        mergeComments.SelectedIndex = 1;
        for (int attempt = 0; attempt < 50 && !result.Text.Contains("MATCHED /*"); attempt++) await Task.Delay(100);
        Require(result.Text.Contains("MATCHED /* Existing item */ AND -- Price changed"), "MERGE comment preview failed");
        var mergeSample = code.Text;
        search.Text = "rules.execute.parameters.listIndent";
        Require(tree.SelectedNode?.Tag is SettingsField[] fields && fields.Length > 5 && fields.Count(f => f.RuleKey == "execute.parameters.listIndent") == 5, "Navigation must group related rules");
        Require(Descendants(editor).OfType<Label>().Any(c => c.AccessibleName == "Section:execute.parameters"), "Details must have a heading in the right pane");
        Require(!Descendants(editor).Any(c => c.AccessibleName == "rules.routine.parameters.listIndent.offset"), "Search must narrow the detail sections within a page");
        Require(code.Text.StartsWith("EXEC ", StringComparison.Ordinal), "Search must choose an example for the visible detail section");
        var offset = Descendants(editor).OfType<NumericUpDown>().Single(c => c.AccessibleName == "rules.execute.parameters.listIndent.offset");
        offset.Value = 2; Require((int)editor.Model.Get(offset.AccessibleName) == 2, "Immediate numeric edit failed");
        code.Text = mergeSample.Replace("Existing item", "unsafe */ text");
        FormatButton().PerformClick();
        bool HasSkipReason() => Descendants(editor).OfType<Label>().Any(c => c.Text.Contains(english ? "delimiter" : "граница блока"));
        for (int attempt = 0; attempt < 50 && !HasSkipReason(); attempt++) await Task.Delay(100);
        Require(HasSkipReason() && result.Text.Contains("-- unsafe */ text"), "Unsafe MERGE comment was not explained");
        search.Text = mergeId;
        Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == mergeId).SelectedIndex = 0;
        const string combineId = "rules.layout.combineCommentGroups";
        const string quoteId = "rules.layout.quoteCommentedStarProjection";
        search.Text = combineId;
        var combine = Descendants(editor).OfType<CheckBox>().Single(c => c.AccessibleName == combineId);
        Require(!combine.Checked, "The default profile must keep comment groups as written");
        code.Text = "-- Check the item\n-- Read the latest price\n-- Keep the existing currency\nSELECT 1;";
        combine.Checked = true;
        bool HasCombinedGroup() => result.Text.Contains("/*") && result.Text.Contains("Keep the existing currency");
        for (int attempt = 0; attempt < 50 && !HasCombinedGroup(); attempt++) await Task.Delay(100);
        Require(HasCombinedGroup(), "The comment group preview must keep the original text");
        search.Text = quoteId;
        var quote = Descendants(editor).OfType<CheckBox>().Single(c => c.AccessibleName == quoteId);
        Require(!quote.Checked, "Commented projections require explicit opt-in");
        code.Text = "SELECT p.id\n/* Existing description */\n-- , p.price, p.*\nFROM dbo.prices AS p;";
        quote.Checked = true;
        for (int attempt = 0; attempt < 50 && !result.Text.Contains("/* `, p.price, p.*` */"); attempt++) await Task.Delay(100);
        Require(result.Text.Contains("/* `, p.price, p.*` */"), "The projection preview must retain the final asterisk");
        const string decorationId = "rules.layout.normalizeCommentDecorations";
        search.Text = decorationId;
        var decoration = Descendants(editor).OfType<CheckBox>().Single(c => c.AccessibleName == decorationId);
        Require(!decoration.Checked, "The default profile must retain comment decoration");
        code.Text = "--- Price history ---\nSELECT 1;\n---------\nSELECT 2;";
        decoration.Checked = true;
        bool HasNormalizedDecoration() => result.Text.Contains("-- Price history") && result.Text.Contains("-- ======");
        for (int attempt = 0; attempt < 50 && !HasNormalizedDecoration(); attempt++) await Task.Delay(100);
        Require(HasNormalizedDecoration(), "The preview must normalize the heading and keep the divider width");
        const string nestedReplaceId = "rules.layout.nestedReplace";
        search.Text = nestedReplaceId;
        var nestedReplace = Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == nestedReplaceId);
        Require(nestedReplace.SelectedIndex == 0 && nestedReplace.Items.Count == 2, "Nested REPLACE must be opt-in");
        code.Text = "RETURN " + string.Concat(Enumerable.Repeat("REPLACE(", 20)) + "@value"
            + string.Concat(Enumerable.Repeat(" COLLATE Cyrillic_General_CS_AS, N'а', N'a')", 20)) + ";";
        nestedReplace.SelectedIndex = 1;
        bool HasNestedReplace() => result.Lines.Count(line => line.TrimEnd().EndsWith("REPLACE(")) == 20
            && result.Lines.All(line => line.Length <= 160);
        for (int attempt = 0; attempt < 50 && !HasNestedReplace(); attempt++) await Task.Delay(100);
        Require(HasNestedReplace(), "The preview must fit all nested calls in the configured width");
        code.Text = "select Id, N'Test' from dbo.Items; -- comment";
        Require(result.Text == "", "Typing retained stale preview");
        int selectionStart = code.SelectionStart; code.Select(0, 6); Color keyword = code.SelectionColor;
        code.Select(code.Text.IndexOf("N'Test'", StringComparison.Ordinal), 7); Color literal = code.SelectionColor;
        Require(keyword != literal && keyword != code.ForeColor, "SQL syntax colors not applied"); code.Select(selectionStart, 0);
        FormatButton().PerformClick(); await Task.Delay(800); Require(result.Text.Contains("SELECT"), "Custom SQL preview failed");
        search.Text = windowId;
        Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == concatId).SelectedIndex = 2;
        Require(code.Text.Contains("N'Test'"), "Changing a single-line preference replaced custom SQL");
        search.Text = "rules.execute.parameters.stackList"; Require(code.Text.Contains("N'Test'"), "Page change replaced custom SQL");
        search.Text = "no-matching-setting"; Require(tree.Nodes.Count == 0 && result.Text == "", "No-results state retained stale output");
        search.Text = "rules.execute.parameters.stackList";
        var choice = Descendants(editor).OfType<ComboBox>().Single(c => c.AccessibleName == "rules.execute.parameters.stackList"); choice.SelectedIndex = 1;
        editor.ShowProfiles();
        var name = controls.OfType<TextBox>().Single(c => c.AccessibleName == "ActiveProfileName"); name.Text = "UI smoke";
        var hotkey = controls.OfType<TextBox>().Single(c => c.AccessibleName == "FormatShortcut");
        var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        keyDown.Invoke(hotkey, new object[] { new KeyEventArgs(Keys.Shift | Keys.Alt | Keys.F) });
        Require(editor.Shortcut == "Alt+Shift+F", "Shortcut field did not capture Shift+Alt+F");
        keyDown.Invoke(hotkey, new object[] { new KeyEventArgs(Keys.Control | Keys.Alt | Keys.F) });
        Require(editor.Shortcut == "Ctrl+Alt+F", "Shortcut field did not capture the requested keys");
        var analysisEnabled = controls.OfType<CheckBox>().Single(c => c.AccessibleName == "analysis.enabled");
        var ruleEnabled = controls.OfType<CheckBox>().Single(c => c.AccessibleName == "analysis.TSQL001.enabled");
        var ruleSeverity = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "analysis.TSQL004.severity");
        var historyAge = controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == "history.maxAgeDays");
        var environmentRules = controls.OfType<DataGridView>().Single(c => c.AccessibleName == "EnvironmentRules");
        Require(environmentRules.Rows.Count == 0, "Environments must default to unknown without configured rules");
        Require(environmentRules.Columns[1].HeaderText == (english ? "Server contains" : "Сервер содержит"), "Environment columns not localized");
        Require(((DataGridViewComboBoxColumn)environmentRules.Columns[0]).Items.Cast<string>()
            .SequenceEqual(new[] { "DEV", "TEST", "INT", "PREPROD", "PROD" }), "Environment choices must follow deployment order");
        Require(environmentRules.Columns[4] is DataGridViewButtonColumn, "Environment colors must be selected by a palette button");
        editor.Features = new EditorFeaturesSettings(environments: new SqlEnvironmentConfiguration(new[] {
            new SqlEnvironmentRule(SqlEnvironmentKind.Prod, "prod"), new SqlEnvironmentRule(SqlEnvironmentKind.Dev, "dev"),
            new SqlEnvironmentRule(SqlEnvironmentKind.Preprod, "preprod"), new SqlEnvironmentRule(SqlEnvironmentKind.Test, "test"),
            new SqlEnvironmentRule(SqlEnvironmentKind.Int, "int") }));
        Require(environmentRules.Rows.Cast<DataGridViewRow>().Select(row => (string)row.Cells[0].Value)
            .SequenceEqual(new[] { "DEV", "TEST", "INT", "PREPROD", "PROD" }), "Loaded environments are not sorted");
        environmentRules.CurrentCell = environmentRules.Rows[0].Cells[0];
        Require(environmentRules.BeginEdit(true), "Cannot edit environment type");
        ((ComboBox)environmentRules.EditingControl).SelectedItem = "PROD";
        Require(environmentRules.EndEdit(), "Cannot commit environment type");
        Application.DoEvents();
        Require(environmentRules.Rows.Cast<DataGridViewRow>().Select(row => (string)row.Cells[0].Value)
            .SequenceEqual(new[] { "TEST", "INT", "PREPROD", "PROD", "PROD" }), "Edited environments are not sorted");
        Require((string)environmentRules.Rows[3].Cells[1].Value == "dev", "Sorting changed the order of rules in the same environment");
        editor.Features = new EditorFeaturesSettings();
        controls.OfType<Button>().Single(c => c.AccessibleName == "AddEnvironmentRule").PerformClick();
        environmentRules.CancelEdit();
        Require(environmentRules.Rows.Count == 1, "Add environment rule did not add a row");
        environmentRules.Rows[0].Cells[0].Value = "PROD";
        Require((string)environmentRules.Rows[0].Cells[4].Value == SqlEnvironmentRule.DefaultColor(SqlEnvironmentKind.Prod), "Changing environment must update its default color");
        environmentRules.Rows[0].Cells[1].Value = "sql-prod";
        environmentRules.Rows[0].Cells[2].Value = "Accounting";
        environmentRules.Rows[0].Cells[4].Value = "#902020";
        environmentRules.Rows[0].Cells[0].Value = "PREPROD";
        Require((string)environmentRules.Rows[0].Cells[4].Value == "#902020", "Changing environment must preserve a custom color");
        environmentRules.Rows[0].Cells[0].Value = "PROD";
        tabs.SelectedIndex = 2;
        Application.DoEvents();
        Require(FullyVisible(analysisEnabled) && FullyVisible(ruleSeverity), "Analysis settings are clipped");
        Capture(window, english, dark, "analysis");
        analysisEnabled.Checked = false; ruleEnabled.Checked = false; ruleSeverity.SelectedIndex = 2; historyAge.Value = 14;
        Require(analysisEnabled.Text == (english ? "Enable analysis on command" : "Включить анализ по команде"), "Analysis controls not localized");
        int saves = 0; string? savedJson = null, savedFeatures = null;
        editor.SaveRequested += () => { saves++; savedJson = editor.Model.Export(); savedFeatures = editor.Features.Serialize(); };
        Descendants(tabs.TabPages[2]).OfType<Button>().Single(c => c.Text == (english ? "Save" : "Сохранить")).PerformClick();
        tabs.SelectedIndex = 0;
        Require(saves == 1 && window.Visible, "Save must persist without closing");
        Require(editor.Profiles.Contains("UI smoke") && editor.Profiles.DefaultProfileId == "user:UI smoke", "Save must update the active named profile");
        Require(UserProfileStore.Deserialize(editor.Profiles.Serialize()).DefaultProfileId == "user:UI smoke", "Active profile not persisted");
        var restoredFeatures = EditorFeaturesSettings.Deserialize(savedFeatures);
        Require(!restoredFeatures.Analysis.Enabled && restoredFeatures.Analysis.DisabledRules.Contains("TSQL001") &&
            restoredFeatures.Analysis.SeverityOverrides["TSQL004"] == TSqlFormatter.Core.Analysis.AnalysisSeverity.Warning &&
            restoredFeatures.HistoryMaxAgeDays == 14, "Editor features did not round-trip through save");
        var environmentRule = restoredFeatures.Environments.Rules.Single();
        Require(environmentRule.Kind == SqlEnvironmentKind.Prod && environmentRule.ServerContains == "sql-prod" &&
            environmentRule.DatabaseContains == "Accounting" && environmentRule.Color == "#902020", "Environment rules did not round-trip through save");
        environmentRules.Rows[0].Cells[1].Value = "unsaved";
        Require(EditorFeaturesSettings.Deserialize(savedFeatures).Environments.Rules[0].ServerContains == "sql-prod", "Unsaved environment edits changed storage");
        historyAge.Value = 7;
        Require(EditorFeaturesSettings.Deserialize(savedFeatures).HistoryMaxAgeDays == 14, "Unsaved feature edits changed saved settings");
        editor.Features = restoredFeatures;
        Require(historyAge.Value == 14, "Loading settings did not update feature controls");
        Require((string)environmentRules.Rows[0].Cells[1].Value == "sql-prod", "Loading settings lost the environment rule");
        environmentRules.Rows[0].Cells[1].Value = ""; environmentRules.Rows[0].Cells[2].Value = "";
        bool invalidRuleRejected = false;
        try { editor.PrepareSave(); } catch (ArgumentException) { invalidRuleRejected = true; }
        Require(invalidRuleRejected && saves == 1, "An empty catch-all environment rule was accepted");
        controls.OfType<Button>().Single(c => c.AccessibleName == "RemoveEnvironmentRule").PerformClick();
        Require(environmentRules.Rows.Count == 0 && editor.Features.Environments.Rules.Count == 0, "Remove environment rule failed");
        editor.Features = restoredFeatures;
        var selector = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "GeneralActiveProfile"); selector.SelectedIndex = 2;
        var secondSelector = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "FormattingActiveProfile");
        Require(selector.SelectedIndex == secondSelector.SelectedIndex && editor.Profiles.DefaultProfileId == "builtin:Compact", "Active profile selectors are not synchronized");
        selector.SelectedIndex = selector.Items.Count - 1; Require(editor.Profiles.DefaultProfileId == "user:UI smoke", "Named profile cannot be reselected");
        Require((string)editor.Model.Get(concatId) == "always" && (bool)editor.Model.Get(windowId), "Named profile lost single-line preferences");
        tabs.SelectedIndex = 1; search.Clear(); tree.SelectedNode = tree.Nodes[0].Nodes[0]; tree.TopNode = tree.Nodes[0];
        code.Text = "select Id, Name from dbo.Items where Id=1;"; FormatButton().PerformClick(); await Task.Delay(800);
        Capture(window, english, dark, "formatting");
        tree.SelectedNode = tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>()).Single(n => n.Name == "schema.routinesTriggers");
        Require(((SettingsField[])tree.SelectedNode.Tag).All(f => Descendants(editor).Any(c => c.AccessibleName == f.Id)), "Every detail on a combined page must remain editable");
        await Task.Delay(800); Require(result.Text.Contains("SELECT"), "Changing a combined page must refresh the retained custom example");
        Capture(window, english, dark, "details");
        tree.SelectedNode = tree.Nodes[0].Nodes[0];
        window.Size = window.MinimumSize;
        Require(search.Visible && code.Visible && tree.Visible, "Controls missing at minimum window size");
        window.Size = new Size(1280, 860); tabs.SelectedIndex = 0; Capture(window, english, dark, "general");
        tabs.SelectedIndex = 1; code.Text = "SELECT FROM;"; FormatButton().PerformClick(); await Task.Delay(800); Require(result.Text == "", "Invalid SQL produced formatted output");
        search.Text = "indent.size"; indent = Descendants(editor).OfType<NumericUpDown>().Single(c => c.AccessibleName == "indent.size"); indent.Value = 3;
        Require(saves == 1 && savedJson != editor.Model.Export(), "Unsaved changes must not update the saved baseline");
        VerifySafetyWindow(window, english, dark);
        VerifyQueryResultsWindows(window, english, dark);
        window.DialogResult = DialogResult.Cancel;
    }
    private static void VerifyGeneralLayout(Form window, TabPage generalTab, bool english, bool dark)
    {
        var scroll = Descendants(generalTab).OfType<Panel>().Single(c => c.AutoScroll);
        var save = Descendants(generalTab).OfType<Button>().Single(c => c.Text == (english ? "Save" : "Сохранить"));
        var add = Descendants(generalTab).OfType<Button>().Single(c => c.AccessibleName == "AddEnvironmentRule");
        var remove = Descendants(generalTab).OfType<Button>().Single(c => c.AccessibleName == "RemoveEnvironmentRule");
        var dialogButtons = Descendants(window).OfType<Button>().Where(c => c.AccessibleName is "CloseSettings" or "SaveAndCloseSettings").ToArray();
        var buttons = Descendants(window).OfType<Button>().ToArray();
        Require(buttons.All(button => button is SettingsButton && button.Font.Equals(save.Font) && button.MinimumSize == save.MinimumSize &&
            button.Height == save.Height && button.Width == save.Width), "Settings buttons must use consistent sizing and typography");
        var originalSize = window.Size;
        foreach (var size in new[] { originalSize, window.MinimumSize })
        {
            window.Size = size; Application.DoEvents();
            scroll.AutoScrollPosition = Point.Empty; Application.DoEvents();
            Require(FullyVisible(save), "General Save is clipped at the top of the scroll area");
            var savePosition = save.PointToScreen(Point.Empty);
            scroll.AutoScrollPosition = new Point(0, scroll.VerticalScroll.Maximum); Application.DoEvents();
            Capture(window, english, dark, size == originalSize ? "general-bottom" : "general-bottom-minimum");
            Require(FullyVisible(save) && save.PointToScreen(Point.Empty) == savePosition, "General Save moved or was clipped while scrolling");
            Require(scroll.RectangleToScreen(scroll.ClientRectangle).Bottom <= save.RectangleToScreen(save.ClientRectangle).Top,
                "General scroll area overlaps its Save button");
            Require(FullyVisible(add) && FullyVisible(remove), "Environment actions cannot be fully reached by scrolling");
            Require(dialogButtons.Length == 2 && dialogButtons.All(FullyVisible), "Settings dialog actions are clipped");
        }
        window.Size = originalSize; scroll.AutoScrollPosition = Point.Empty; Application.DoEvents();
    }
    private static void VerifyFormattingLayout(Form window, TabPage tab, TreeView tree, TreeNode[] pages)
    {
        var scroll = Descendants(tab).OfType<Panel>().Single(c => c.AccessibleName == "FormattingOptionsScroll");
        var originalSize = window.Size;
        foreach (var size in new[] { originalSize, window.MinimumSize })
        {
            window.Size = size; Application.DoEvents();
            foreach (var page in pages)
            {
                tree.SelectedNode = page; Application.DoEvents();
                var fields = Descendants(scroll).Where(c => c is Label or CheckBox or ComboBox or NumericUpDown).ToArray();
                var viewport = scroll.RectangleToScreen(scroll.ClientRectangle);
                foreach (var field in fields)
                {
                    var bounds = field.RectangleToScreen(field.ClientRectangle);
                    Require(bounds.Left >= viewport.Left && bounds.Right <= viewport.Right, "Formatting option extends beyond the scroll width: " + field.Text);
                    if (field is Label or CheckBox)
                        Require(field.Height >= field.GetPreferredSize(new Size(field.Width, 0)).Height, "Formatting text is clipped: " + field.Text);
                }
                scroll.ScrollControlIntoView(fields.Last()); Application.DoEvents();
                Require(FullyVisible(fields.Last()), "Last formatting option cannot be fully reached: " + fields.Last().Text);
            }
        }
        window.Size = originalSize; Application.DoEvents();
    }
    private static bool FullyVisible(Control control)
    {
        var bounds = control.RectangleToScreen(control.ClientRectangle);
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
            if (!parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds))
            {
                Console.WriteLine($"{control.Text}: {bounds} outside {parent.GetType().Name} {parent.RectangleToScreen(parent.ClientRectangle)}");
                return false;
            }
        return control.Visible;
    }
    private static void VerifySafetyWindow(Form owner, bool english, bool dark)
    {
        var theme = dark ? new SettingsAppearance(Color.FromArgb(30, 30, 30), Color.FromArgb(220, 220, 220),
            Color.FromArgb(45, 45, 48), Color.FromArgb(0, 122, 204)) : SettingsAppearance.Light;
        var environments = new SqlEnvironmentConfiguration(new[] { new SqlEnvironmentRule(SqlEnvironmentKind.Prod, "prod", color: "#E0F0E0") });
        var check = SqlSafetyCheck.Run("DROP TABLE dbo.T; TRUNCATE TABLE dbo.T; UPDATE dbo.T SET A=1; DELETE FROM dbo.T;",
            new SqlEnvironmentContext("offline.sql", "sql-prod", "Accounting"), environments);
        using (var warning = new DangerousCommandsWindow(check))
        {
            warning.StartPosition = FormStartPosition.Manual; warning.Location = new Point(-2500, -2000);
            warning.ApplyAppearance(theme); warning.Show(owner); Application.DoEvents();
            var labels = Descendants(warning).OfType<Label>().ToArray();
            var banner = labels.Single(c => c.AccessibleName == "EnvironmentBanner");
            Require(banner.Text.Contains("PROD") && banner.BackColor == ColorTranslator.FromHtml("#E0F0E0") && banner.ForeColor == Color.Black,
                "Environment color/contrast or label missing");
            Require(labels.Single(c => c.AccessibleName == "ProductionWarning").Visible, "PROD needs a warning independent of its configured color");
            if (english) Require(!Descendants(warning).Any(c => c.Text.Any(ch => ch >= 'А' && ch <= 'я')), "Russian text leaked into English safety dialog");
            var list = Descendants(warning).OfType<ListView>().Single();
            Require(list.Items.Count == 4 && list.Items[0].SubItems[1].Text == "TSQL006", "Safety findings are missing or out of order");
            Capture(warning, english, dark, "safety-prod");
            list.Items[0].Selected = true;
            Descendants(warning).OfType<Button>().Single(c => c.AccessibleName == "NavigateDangerousFinding").PerformClick();
            Require(warning.SelectedDiagnostic?.Code == "TSQL006", "Safety finding navigation lost its position"); warning.Close();
        }
        var invalid = SqlSafetyCheck.Run("SELECT FROM;", new SqlEnvironmentContext("offline.sql"), SqlEnvironmentConfiguration.Default);
        using var incomplete = new DangerousCommandsWindow(invalid);
        incomplete.StartPosition = FormStartPosition.Manual; incomplete.Location = new Point(-2500, -2000);
        incomplete.ApplyAppearance(theme); incomplete.Show(owner); Application.DoEvents();
        var fields = Descendants(incomplete).OfType<Label>().ToArray();
        Require(!fields.Single(c => c.AccessibleName == "ProductionWarning").Visible, "Unknown context was presented as PROD");
        Require(fields.Single(c => c.AccessibleName == "SafetyStatus").Text.StartsWith(english ? "Check incomplete" : "Проверка не завершена"),
            "A parse error was presented as a successful empty check"); incomplete.Close();
    }
    private static void VerifyQueryResultsWindows(Form owner, bool english, bool dark)
    {
        var theme = dark ? new SettingsAppearance(Color.FromArgb(30, 30, 30), Color.FromArgb(220, 220, 220),
            Color.FromArgb(45, 45, 48), Color.FromArgb(0, 122, 204)) : SettingsAppearance.Light;
        using (var options = new QueryResultsOptionsWindow(ClipboardResultKind.Insert, 3, 2))
        {
            options.StartPosition = FormStartPosition.Manual; options.Location = new Point(-2500, -2000);
            options.ApplyAppearance(theme); options.Show(owner); Application.DoEvents();
            var controls = Descendants(options).ToArray();
            Require(!options.Options.FirstRowHeaders && !options.Options.AllValuesAsText, "TSV options guessed headers or text mode");
            var next = controls.OfType<Button>().Single(c => c.AccessibleName == "TsvContinue");
            var target = controls.OfType<TextBox>().Single(c => c.AccessibleName == "TsvTargetTable");
            target.Text = "dbo.T; DROP TABLE T;"; next.PerformClick();
            Require(options.DialogResult != DialogResult.OK && controls.Single(c => c.AccessibleName == "TsvOptionsError").Text.Length > 0,
                "Invalid table name closed the TSV dialog");
            target.Text = "[dbo].[Target]";
            Require(controls.Single(c => c.AccessibleName == "TsvOptionsError").Text.Length == 0, "Editing the table retained a stale validation error");
            controls.OfType<CheckBox>().Single(c => c.AccessibleName == "TsvHeaders").Checked = true;
            controls.OfType<CheckBox>().Single(c => c.AccessibleName == "TsvAllText").Checked = true;
            Require(options.Options.FirstRowHeaders && options.Options.AllValuesAsText && options.TableName == "[dbo].[Target]", "TSV draft options were lost");
            if (english) Require(!controls.Any(c => c.Text.Any(ch => ch >= 'А' && ch <= 'я')), "Russian text leaked into English TSV options");
            Capture(options, english, dark, "tsv-options");
            next.PerformClick(); Require(options.DialogResult == DialogResult.OK, "Valid TSV options did not continue"); options.Close();
        }
        using (var options = new QueryResultsOptionsWindow(ClipboardResultKind.Statistics, 2, 2))
        {
            options.StartPosition = FormStartPosition.Manual; options.Location = new Point(-2500, -2000);
            options.ApplyAppearance(theme); options.Show(owner); Application.DoEvents();
            Require(!Descendants(options).Single(c => c.AccessibleName == "TsvAllText").Visible, "Statistics must not offer SQL literal options");
            options.DialogResult = DialogResult.Cancel; Require(!options.Options.FirstRowHeaders, "Cancelled TSV draft changed defaults"); options.Close();
        }
        var statistics = TSqlFormatter.Core.QueryResults.TsvStatistics.Calculate(TSqlFormatter.Core.QueryResults.TsvTable.Parse("1\t2.5\nNULL\ttext"));
        using var result = new QueryResultsStatisticsWindow(statistics);
        result.StartPosition = FormStartPosition.Manual; result.Location = new Point(-2500, -2000);
        theme.Apply(result); result.Show(owner); Application.DoEvents();
        var report = Descendants(result).OfType<TextBox>().Single(c => c.AccessibleName == "TsvStatistics");
        Require(report.ReadOnly && report.Text.Contains(english ? "Numeric: 2" : "Числовых: 2") && report.Text.Contains("3.5") && report.Text.Contains("1.75"), "TSV statistics are missing or editable");
        Require(report.BackColor.GetBrightness() < 0.5f == dark, "TSV report theme mismatch");
        if (english) Require(!Descendants(result).Any(c => c.Text.Any(ch => ch >= 'А' && ch <= 'я')), "Russian text leaked into English statistics");
        Capture(result, english, dark, "tsv-statistics"); result.Close();
        using var preview = new TransformationPreviewWindow("TSV preview", "old", "IN (1, 2, NULL)");
        preview.StartPosition = FormStartPosition.Manual; preview.Location = new Point(-2500, -2000);
        theme.Apply(preview); preview.Show(owner); Application.DoEvents();
        foreach (var size in new[] { preview.Size, preview.MinimumSize })
        {
            preview.Size = size; Application.DoEvents();
            foreach (var button in Descendants(preview).OfType<Button>())
                Require(button.Visible && button.Parent!.ClientRectangle.Contains(button.Bounds), "Preview action is outside the button panel");
            foreach (var box in Descendants(preview).OfType<TextBox>())
            {
                var header = box.Parent!.Controls.OfType<Label>().Single();
                Require(box.ReadOnly && box.Top >= header.Bottom && box.Height > box.Font.Height, "Preview header hides the first SQL line");
            }
        }
        Capture(preview, english, dark, "tsv-preview"); preview.Close();
    }
    private static void Capture(Form window, bool english, bool dark, string tab)
    {
        string directory = Path.GetFullPath("artifacts/settings-ui"); Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(window.Width, window.Height); window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
        bitmap.Save(Path.Combine(directory, (english ? "en" : "ru") + "-" + (dark ? "dark" : "light") + "-" + tab + ".png"));
    }
}
