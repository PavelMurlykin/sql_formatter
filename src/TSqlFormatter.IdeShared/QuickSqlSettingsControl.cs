using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.IdeShared;

/// <summary>Edits a single draft, including tabs the user has not visited. No changes escape until Apply.</summary>
internal sealed class QuickSqlSettingsControl : UserControl
{
    private readonly ListBox navigation = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None,
        AccessibleName = "QuickSqlSections" };
    private readonly Panel body = new() { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 0, 0) };
    private readonly Label heading = new() { Dock = DockStyle.Top, Height = 42, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Control[] pages = new Control[7];
    private readonly Dictionary<string, CheckBox> switches = new();
    private readonly Dictionary<string, TextBox> keys = new();
    private readonly QuickSnippetEditor snippets = new();
    private readonly TextBox rules = new() { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Height = 195,
        MaxLength = 65536, AcceptsReturn = true, AccessibleName = "QuickJoinRules" };
    private readonly SettingsComboBox layout = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "QuickColumnLayout" };
    private readonly NumericUpDown cache = new() { Minimum = 0, Maximum = 60, AccessibleName = "QuickCache" };
    private readonly NumericUpDown timeout = new() { Minimum = 1, Maximum = 60, AccessibleName = "QuickTimeout" };
    private readonly Func<IReadOnlyList<SqlSnippet>> read;
    private static readonly string[] Modes = { "Profile", "Inline", "Stack" };
    private string T(string ru, string en) => SettingsAppearance.Text(ru, en);
    internal QuickSqlSettings Original { get; private set; } = new();

    internal QuickSqlSettingsControl(Func<IReadOnlyList<SqlSnippet>>? load = null)
    {
        read = load ?? new SnippetStore().Load;
        AccessibleName = "QuickSqlSettings";
        Padding = new Padding(12, 10, 12, 4);
        var shell = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        navigation.Items.AddRange(new object[]
        {
            T("Основные", "General"),
            T("Сниппеты", "Snippets"),
            T("Раскрытие столбцов", "Column expansion"),
            T("Условия JOIN", "JOIN conditions"),
            T("Генерация запросов", "SQL generation"),
            T("Метаданные", "Metadata"),
            T("Горячие клавиши", "Keyboard shortcuts")
        });
        navigation.Width = navigation.Items.Cast<string>().Max(n => TextRenderer.MeasureText(n, Font).Width) + 52;
        navigation.ItemHeight = Math.Max(30, Font.Height + 14);
        navigation.DrawMode = DrawMode.OwnerDrawFixed;
        navigation.DrawItem += DrawSection;
        var content = new Panel { Dock = DockStyle.Fill };
        heading.Font = new Font(Font, FontStyle.Bold);
        content.Controls.Add(body);
        content.Controls.Add(heading);
        shell.Controls.Add(navigation, 0, 0);
        shell.Controls.Add(content, 1, 0);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        footer.Controls.AddRange(new Control[]
        {
            Button(T("Сохранить", "Save"), () => SaveRequested?.Invoke()),
            Button(T("Импорт…", "Import…"), Import),
            Button(T("Экспорт…", "Export…"), Export),
            Button(T("Сбросить быстрый ввод", "Reset Quick SQL"), ResetDraft)
        });
        Controls.Add(shell);
        Controls.Add(footer);
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i] = i == 1 ? snippets : new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false
            };
            pages[i].Visible = false;
            body.Controls.Add(pages[i]);
        }
        SetupPages();
        navigation.SelectedIndexChanged += (_, _) => SelectPage(navigation.SelectedIndex);
        navigation.SelectedIndex = 0;
    }

    private SettingsAppearance theme = SettingsAppearance.Light;
    internal void ApplyAppearance(SettingsAppearance value)
    {
        theme = value;
        value.Apply(this);
        navigation.BackColor = value.Input;
        navigation.Invalidate();
        snippets.ApplyAppearance(value);
    }

    private void DrawSection(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= navigation.Items.Count) return;
        bool active = (e.State & DrawItemState.Selected) != 0;
        using var fill = new SolidBrush(active ? theme.Accent : theme.Input);
        e.Graphics.FillRectangle(fill, e.Bounds);
        var bounds = Rectangle.Inflate(e.Bounds, -9, 0);
        TextRenderer.DrawText(e.Graphics, (string)navigation.Items[e.Index], e.Font, bounds,
            active ? (theme.Accent.GetBrightness() < .55 ? Color.White : Color.Black) : theme.Foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    private void SelectPage(int selected)
    {
        if (selected < 0) return;
        for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == selected;
        heading.Text = (string)navigation.Items[selected];
        pages[selected].BringToFront();
    }

    internal event Action? SaveRequested;
    internal Func<string>? FormatShortcut;
    private static Button Button(string label, Action click)
    {
        var button = new SettingsButton { Text = label, MinimumSize = new Size(108, 32) };
        button.Click += (_, _) => click();
        return button;
    }

    private void Add(int page, Control item) => pages[page].Controls.Add(item);
    private void Toggle(int page, string key, string ru, string en)
    {
        var box = new CheckBox { Text = T(ru, en), AccessibleName = "Quick." + key, AutoSize = true,
            Padding = new Padding(2, 4, 0, 4), Margin = new Padding(3, 3, 0, 4) };
        switches.Add(key, box);
        Add(page, box);
    }

    private void Note(int page, string ru, string en)
    {
        var label = new Label { Text = T(ru, en), AutoSize = true, MaximumSize = new Size(600, 0),
            Margin = new Padding(4, 12, 0, 10) };
        Add(page, label);
        pages[page].Resize += (_, _) => label.MaximumSize = new Size(Math.Max(220, pages[page].ClientSize.Width - 38), 0);
    }

    private void SetupPages()
    {
        Toggle(0, nameof(QuickSqlSettings.QuickSql), "Включить быстрый ввод SQL", "Enable Quick SQL");
        Toggle(0, nameof(QuickSqlSettings.ExpandOnTab), "Раскрывать сокращения и SQL по Tab", "Expand shortcuts and SQL with Tab");
        Toggle(0, nameof(QuickSqlSettings.ExpandOnSpace), "Раскрывать сниппеты по пробелу", "Expand snippets with Space");
        Toggle(0, nameof(QuickSqlSettings.IgnoreCase), "Игнорировать регистр сокращений", "Ignore shortcut case");
        Toggle(0, nameof(QuickSqlSettings.FormatTemplates), "Форматировать SQL сниппетов при вставке", "Format SQL snippets on insertion");
        Toggle(0, nameof(QuickSqlSettings.NavigateFields), "Переходить между полями по Tab и Shift+Tab", "Move between fields with Tab and Shift+Tab");
        Toggle(0, nameof(QuickSqlSettings.SurroundSelection), "Оборачивать выделение при вводе (, [ или апострофа", "Wrap selection when typing (, [ or a single quote");
        Toggle(0, nameof(QuickSqlSettings.DataSnippets), "Разрешить шаблоны Data, INSERT и UPDATE по Tab", "Allow Data snippets, INSERT and UPDATE with Tab");
        Toggle(2, nameof(QuickSqlSettings.ExpandStars), "Раскрывать * и псевдоним.* в SELECT", "Expand * and alias.* in SELECT");
        Toggle(2, nameof(QuickSqlSettings.ColumnPrefixes), "Добавлять псевдоним или имя источника", "Prefix columns with the source alias or name");
        Toggle(2, nameof(QuickSqlSettings.PickColumns), "Сначала открывать выбор столбцов", "Open the column picker before expansion");
        Toggle(3, nameof(QuickSqlSettings.SuggestJoins), "Предлагать условия JOIN", "Suggest JOIN conditions");
        Toggle(3, nameof(QuickSqlSettings.AutoJoin), "Вставлять единственную проверенную связь без подтверждения", "Insert a single trusted foreign key without confirmation");
        Toggle(3, nameof(QuickSqlSettings.JoinByName), "Сравнивать имена и типы столбцов", "Compare column names and types");
        Toggle(4, nameof(QuickSqlSettings.GenerateCommands), "Генерировать INSERT, UPDATE, EXEC и ALTER", "Generate INSERT, UPDATE, EXEC and ALTER");
        Toggle(4, nameof(QuickSqlSettings.GenerateGroupBy), "Формировать GROUP BY по списку SELECT", "Generate GROUP BY from the SELECT list");
        Toggle(4, nameof(QuickSqlSettings.CommandTypes), "Добавлять комментарии с типами", "Include data type comments");
        Toggle(4, nameof(QuickSqlSettings.DeclareInputs), "Объявлять входные переменные EXEC", "Declare input variables for EXEC");
        Toggle(5, nameof(QuickSqlSettings.QuickSqlCatalog), "Читать метаданные активной базы", "Read active database metadata");
        Note(0, "Shift+Tab открывает выбор столбцов. Esc завершает переходы по полям. Для вставки сниппета из меню используйте команду «Вставить сниппет».",
            "Shift+Tab opens the column picker. Esc ends field navigation. Use Insert Snippet to insert from the menu.");
        Note(2, "Расположение столбцов при раскрытии", "Column layout on expansion");
        layout.Items.AddRange(new object[] { T("Из профиля", "From profile"), T("В одну строку", "Inline"), T("По одному в строке", "One per line") });
        layout.Width = 260;
        Add(2, layout);
        Note(2, "В окне выбора псевдонимы и переносы можно изменить для одной вставки.", "The picker lets you override prefixes and line breaks for one insertion.");
        Note(3, "Связи по одной на строку. Составной ключ соедините через AND. Явные правила требуют подтверждения.",
            "One relationship per line. Use AND for a composite key. Custom mappings require confirmation.");
        Note(3, "dbo.Orders.ClientId = dbo.Clients.Id", "dbo.Orders.ClientId = dbo.Clients.Id");
        pages[3].Resize += (_, _) => rules.Width = Math.Max(240, pages[3].ClientSize.Width - 40);
        Add(3, rules);
        Note(4, "Для INSERT и UPDATE включите также шаблоны Data. Генератор вставляет только текст.",
            "INSERT and UPDATE also require Data templates. Generation only inserts text.");
        Note(5, "Хранить метаданные, минут (0 отключает кэш)", "Cache lifetime in minutes (0 disables caching)");
        Add(5, cache);
        Note(5, "Ожидание подсказки, секунд (1–60)", "Suggestion timeout in seconds (1–60)");
        Add(5, timeout);
        Note(5, "После сохранения выключение доступа отменяет запросы и очищает кэш. Определения и строка подключения не экспортируются.",
            "Saving with access disabled cancels requests and clears the cache. Definitions and connection strings stay out of exports.");
        BuildKeys();
    }

    private void BuildKeys()
    {
        Note(6, "Нажмите сочетание с Ctrl или Alt и буквой или цифрой либо F1–F24. Delete очищает поле. Tab и Esc зарезервированы.",
            "Press Ctrl or Alt with a letter or digit, or use F1–F24. Delete clears the binding. Tab and Esc are reserved.");
        foreach (var command in QuickSqlKeys.Commands)
        {
            string caption = T(command.Ru, command.En);
            var row = new FlowLayoutPanel { WrapContents = false, AutoSize = true, Margin = new Padding(0, 1, 0, 1) };
            var box = new TextBox { ReadOnly = true, Width = 187, AccessibleName = "QuickKey." + command.Code };
            keys.Add(command.Code, box);
            box.KeyDown += (_, e) =>
            {
                if (e.KeyCode is Keys.Tab or Keys.Escape or Keys.ControlKey or Keys.ShiftKey or Keys.Menu) return;
                e.SuppressKeyPress = true;
                if (e.KeyCode is Keys.Back or Keys.Delete) { box.Clear(); return; }
                string key = e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9 ? ((int)e.KeyCode - (int)Keys.D0).ToString() : e.KeyCode.ToString();
                try { box.Text = QuickSqlKeys.Normalize((e.Control ? "Ctrl+" : "") + (e.Shift ? "Shift+" : "") + (e.Alt ? "Alt+" : "") + key); }
                catch (ArgumentException) { box.SelectAll(); }
            };
            row.Controls.Add(new Label { Width = 265, Height = 31, Text = caption, TextAlign = ContentAlignment.MiddleLeft });
            row.Controls.Add(box);
            row.Controls.Add(Button(T("Сбросить", "Reset"), () => box.Text = command.Default));
            Add(6, row);
        }
    }

    internal void LoadDraft(QuickSqlSettings source)
    {
        Original = source.Copy();
        Display(source);
    }

    private void Display(QuickSqlSettings source)
    {
        var library = new QuickSnippetLibrary(read(), source);
        switches[nameof(source.QuickSql)].Checked = source.QuickSql;
        switches[nameof(source.ExpandOnTab)].Checked = source.ExpandOnTab;
        switches[nameof(source.ExpandOnSpace)].Checked = source.ExpandOnSpace;
        switches[nameof(source.IgnoreCase)].Checked = source.IgnoreCase;
        switches[nameof(source.FormatTemplates)].Checked = source.FormatTemplates;
        switches[nameof(source.NavigateFields)].Checked = source.NavigateFields;
        switches[nameof(source.SurroundSelection)].Checked = source.SurroundSelection;
        switches[nameof(source.DataSnippets)].Checked = source.DataSnippets;
        switches[nameof(source.ExpandStars)].Checked = source.ExpandStars;
        switches[nameof(source.ColumnPrefixes)].Checked = source.ColumnPrefixes;
        switches[nameof(source.PickColumns)].Checked = source.PickColumns;
        switches[nameof(source.SuggestJoins)].Checked = source.SuggestJoins;
        switches[nameof(source.AutoJoin)].Checked = source.AutoJoin;
        switches[nameof(source.JoinByName)].Checked = source.JoinByName;
        switches[nameof(source.GenerateCommands)].Checked = source.GenerateCommands;
        switches[nameof(source.GenerateGroupBy)].Checked = source.GenerateGroupBy;
        switches[nameof(source.CommandTypes)].Checked = source.CommandTypes;
        switches[nameof(source.DeclareInputs)].Checked = source.DeclareInputs;
        switches[nameof(source.QuickSqlCatalog)].Checked = source.QuickSqlCatalog;
        timeout.Value = source.TimeoutSeconds;
        cache.Value = source.CacheMinutes;
        rules.Text = source.JoinRules;
        layout.SelectedIndex = Array.IndexOf(Modes, source.ColumnLayout);
        foreach (var c in QuickSqlKeys.Commands) keys[c.Code].Text = source.Keys.TryGetValue(c.Code, out var key) ? key : c.Default;
        snippets.LoadDraft(library);
    }

    internal QuickSqlSettings ValidatedDraft(string shortcut)
    {
        var draft = Collect();
        try
        {
            draft.Validate(shortcut);
            snippets.SaveTo(draft);
            draft.Serialize();
            return draft;
        }
        catch (ArgumentException ex) { throw ValidationIssue(ex); }
    }

    internal void ValidateDraft(string shortcut) => ValidatedDraft(shortcut);
    internal void Accept(QuickSqlSettings draft) => Original = draft.Copy();

    private QuickSqlSettings Collect()
    {
        var draft = new QuickSqlSettings
        {
            QuickSql = switches[nameof(QuickSqlSettings.QuickSql)].Checked,
            ExpandOnTab = switches[nameof(QuickSqlSettings.ExpandOnTab)].Checked,
            ExpandOnSpace = switches[nameof(QuickSqlSettings.ExpandOnSpace)].Checked,
            IgnoreCase = switches[nameof(QuickSqlSettings.IgnoreCase)].Checked,
            FormatTemplates = switches[nameof(QuickSqlSettings.FormatTemplates)].Checked,
            NavigateFields = switches[nameof(QuickSqlSettings.NavigateFields)].Checked,
            SurroundSelection = switches[nameof(QuickSqlSettings.SurroundSelection)].Checked,
            DataSnippets = switches[nameof(QuickSqlSettings.DataSnippets)].Checked,
            ExpandStars = switches[nameof(QuickSqlSettings.ExpandStars)].Checked,
            ColumnPrefixes = switches[nameof(QuickSqlSettings.ColumnPrefixes)].Checked,
            PickColumns = switches[nameof(QuickSqlSettings.PickColumns)].Checked,
            SuggestJoins = switches[nameof(QuickSqlSettings.SuggestJoins)].Checked,
            AutoJoin = switches[nameof(QuickSqlSettings.AutoJoin)].Checked,
            JoinByName = switches[nameof(QuickSqlSettings.JoinByName)].Checked,
            GenerateCommands = switches[nameof(QuickSqlSettings.GenerateCommands)].Checked,
            GenerateGroupBy = switches[nameof(QuickSqlSettings.GenerateGroupBy)].Checked,
            CommandTypes = switches[nameof(QuickSqlSettings.CommandTypes)].Checked,
            DeclareInputs = switches[nameof(QuickSqlSettings.DeclareInputs)].Checked,
            QuickSqlCatalog = switches[nameof(QuickSqlSettings.QuickSqlCatalog)].Checked,
            CacheMinutes = (int)cache.Value, TimeoutSeconds = (int)timeout.Value,
            JoinRules = rules.Text, ColumnLayout = Modes[layout.SelectedIndex]
        };
        foreach (var c in QuickSqlKeys.Commands) draft.Keys[c.Code] = keys[c.Code].Text;
        return draft;
    }

    private ArgumentException ValidationIssue(ArgumentException error)
    {
        string[] fields = error.Message.Split(new[] { ':' }, 2);
        string info = fields.Length == 2 ? fields[1] : "";
        string message = fields[0] switch
        {
            "join" => T("Исправьте правило JOIN в строке ", "Correct JOIN mapping on line ") + info,
            "conflict" => T("Сочетание уже используется. ", "Shortcut is already assigned. ") + info,
            "key" => T("Недопустимое сочетание клавиш. ", "Invalid keyboard shortcut. ") + info,
            "size" => T("Размер файла до 4 МиБ.", "The file size limit is 4 MiB."),
            "duplicate" => T("Сокращение или псевдоним уже используется. ", "Shortcut or alias already in use. ") + info,
            "data" => T("Сохраните категорию Data для шаблона ", "Keep the Data category for ") + info,
            "word" => T("Сокращение должно быть словом без пробелов. ", "Use a shortcut word without spaces. ") + info,
            "snippet" => T("Проверьте название, шаблон и контекст. ", "Check the name, template and context. ") + info,
            _ => T("Проверьте структуру и версию файла Quick SQL.", "Check the Quick SQL file format and version.")
        };
        return new ArgumentException(message, error);
    }

    private void ResetDraft()
    {
        if (Ask(T("Сбросить черновик всех семи разделов? Личные файлы останутся в папке сниппетов.",
            "Reset all seven draft sections? User files will stay in the snippets folder."))) Display(new QuickSqlSettings());
    }

    private bool Ask(string text) => MessageBox.Show(this, text, "Quick SQL", MessageBoxButtons.YesNo,
        MessageBoxIcon.Question) == DialogResult.Yes;

    internal void ImportText(string json)
    {
        QuickSqlSettings incoming = QuickSqlExchange.Import(json, read(), () => ValidatedDraftForMerge());
        Display(incoming);
    }

    private QuickSqlSettings ValidatedDraftForMerge()
    {
        var draft = Collect();
        snippets.SaveTo(draft);
        return draft;
    }

    private void Import()
    {
        using var dialog = new OpenFileDialog { Filter = "Quick SQL (*.json)|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > QuickSqlSettings.Limit) throw new ArgumentException("size");
            string json = File.ReadAllText(dialog.FileName);
            if (Ask(T("Загрузить настройки или сниппеты в черновик? Для вступления в силу нажмите «Сохранить».",
                "Load settings or snippets into this draft? Save to apply the changes."))) ImportText(json);
        }
        catch (ArgumentException ex) { Error(ValidationIssue(ex).Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error(ex.Message); }
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "Quick SQL (*.json)|*.json", DefaultExt = "json",
            AddExtension = true, OverwritePrompt = true, FileName = "quick-sql.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var draft = ValidatedDraft(FormatShortcut?.Invoke() ?? "");
            var json = QuickSqlExchange.Export(draft, read());
            File.WriteAllText(dialog.FileName, json, new UTF8Encoding(false));
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void Error(string error) => MessageBox.Show(this, error, "Quick SQL", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
