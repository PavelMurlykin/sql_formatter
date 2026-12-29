using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TSqlFormatter.Configuration;

namespace TSqlFormatter.IdeShared;

internal sealed class QuickSnippetEditor : UserControl
{
    private readonly TextBox search = Box("Search");
    private readonly TextBox shortcut = Box("Shortcut"), title = Box("Name"), category = Box("Category");
    private readonly TextBox description = Box("Description"), aliases = Box("Aliases"), template = Box("Body");
    private readonly CheckBox enabled = new() { AutoSize = true, AccessibleName = "SnippetEnabled" };
    private readonly SettingsComboBox context = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, RowHeadersVisible = false, MultiSelect = false, AutoGenerateColumns = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, ReadOnly = true, AllowUserToResizeRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BorderStyle = BorderStyle.FixedSingle, AccessibleName = "SnippetLibrary"
    };
    private readonly Label summary = new() { AutoSize = true, Padding = new Padding(3, 5, 6, 0) };
    private readonly Button restore;
    private readonly Button remove;
    private readonly Button duplicate;
    private QuickSnippetLibrary catalog = null!;
    private QuickTemplate? current;
    private bool loading;
    private readonly Panel fields = new() { AutoScroll = true, Dock = DockStyle.Fill };
    private static readonly string[] Contexts = { "statement", "expression", "clause" };
    private static string T(string ru, string en) => SettingsAppearance.Text(ru, en);
    private static TextBox Box(string key) => new() { Dock = DockStyle.Fill, AccessibleName = "Snippet" + key };

    internal QuickSnippetEditor()
    {
        Dock = DockStyle.Fill;
        AccessibleName = "QuickSnippets";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 39));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 61));
        var find = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3 };
        find.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        find.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        find.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        find.Controls.Add(Caption(T("Поиск", "Search")), 0, 0);
        find.Controls.Add(search, 1, 0);
        find.Controls.Add(summary, 2, 0);
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = T("Вкл.", "On"), Width = 60,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None });
        foreach (var header in new[] { T("Сокращение", "Shortcut"), T("Название", "Name"), T("Категория", "Category") })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = header, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns[2].FillWeight = 198;
        var tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
        var create = Button(T("Создать", "New"), () => Insert(null));
        duplicate = Button(T("Копировать", "Duplicate"), () => Insert(current));
        remove = Button(T("Удалить", "Delete"), Delete);
        restore = Button(T("Восстановить", "Restore"), Restore);
        tools.Controls.AddRange(new Control[] { create, duplicate, remove, restore });
        enabled.Text = T("Включён", "Enabled");
        context.Items.AddRange(new object[] { T("Оператор", "Statement"), T("Выражение", "Expression"), T("Часть запроса", "Clause") });
        context.AccessibleName = "SnippetContext";
        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(0, 4, 18, 8) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        void Field(int row, int col, string caption, Control input)
        {
            form.Controls.Add(Caption(caption), col, row);
            form.Controls.Add(input, col + 1, row);
            input.AccessibleDescription = caption;
        }
        Field(0, 0, T("Сокращение", "Shortcut"), shortcut);
        Field(0, 2, T("Категория", "Category"), category);
        Field(1, 0, T("Название", "Name"), title);
        Field(1, 2, T("Контекст", "Context"), context);
        Field(2, 0, T("Псевдонимы", "Aliases"), aliases);
        form.Controls.Add(enabled, 3, 2);
        Field(3, 0, T("Описание", "Description"), description);
        form.SetColumnSpan(description, 3);
        template.Multiline = true;
        template.WordWrap = false;
        template.ScrollBars = ScrollBars.Both;
        template.AcceptsReturn = true;
        template.AcceptsTab = true;
        template.Font = new Font("Consolas", 10);
        template.MinimumSize = new Size(100, 145);
        template.MaxLength = 256 * 1024;
        Field(4, 0, T("Шаблон", "Template"), template);
        form.SetColumnSpan(template, 3);
        var tip = Caption(T("Псевдонимы через запятую. Поля: $name$, $selected$, $cursor$.",
            "Comma-separated aliases. Fields: $name$, $selected$, $cursor$."));
        form.Controls.Add(tip, 0, 5);
        form.SetColumnSpan(tip, 4);
        fields.Controls.Add(form);
        layout.Controls.Add(find, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        layout.Controls.Add(tools, 0, 2);
        layout.Controls.Add(fields, 0, 3);
        Controls.Add(layout);

        search.TextChanged += (_, _) => { if (!loading) Filter(current); };
        grid.SelectionChanged += (_, _) =>
        {
            if (!loading && grid.CurrentRow?.Tag is QuickTemplate row) Display(row);
        };
        grid.CellContentClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
            var row = (QuickTemplate)grid.Rows[e.RowIndex].Tag;
            row.Enabled = !row.Enabled;
            grid.Rows[e.RowIndex].Cells[0].Value = row.Enabled;
            if (ReferenceEquals(row, current)) enabled.Checked = row.Enabled;
        };
        foreach (var field in new[] { shortcut, title, description, aliases, category, template })
            field.TextChanged += (_, _) => Changed();
        enabled.CheckedChanged += (_, _) => Changed();
        context.SelectedIndexChanged += (_, _) => Changed();
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Padding = new Padding(0, 5, 6, 0) };

    private static SettingsButton Button(string text, Action run)
    {
        var b = new SettingsButton { Text = text, MinimumSize = new Size(96, 28), Padding = new Padding(5, 2, 5, 2) };
        b.Click += (_, _) => run();
        return b;
    }

    internal void ApplyAppearance(SettingsAppearance look)
    {
        grid.DefaultCellStyle.SelectionBackColor = look.Accent;
        grid.DefaultCellStyle.SelectionForeColor = look.Accent.GetBrightness() < .55 ? Color.White : Color.Black;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = look.Foreground;
        grid.ColumnHeadersDefaultCellStyle.BackColor = look.Background;
        template.BackColor = look.Input;
        template.ForeColor = look.Foreground;
        grid.Invalidate();
    }

    internal void LoadDraft(QuickSnippetLibrary library)
    {
        catalog = library;
        loading = true;
        search.Clear();
        Filter(null);
    }

    internal void SaveTo(QuickSqlSettings draft) => catalog.SaveTo(draft);

    private void Filter(QuickTemplate? selected)
    {
        loading = true;
        string query = search.Text.Trim();
        var rows = catalog.Visible.Where(t => query.Length == 0 ||
            new[] { t.Name, t.Shortcut, t.Description, t.Category }.Concat(t.Aliases)
            .Any(s => s.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
        grid.SuspendLayout();
        try
        {
            grid.Rows.Clear();
            foreach (var item in rows)
                grid.Rows[grid.Rows.Add(item.Enabled, item.Shortcut, item.Name, item.Category)].Tag = item;
            if (rows.Count != 0) grid.CurrentCell = grid.Rows[Math.Max(0, rows.IndexOf(selected!))].Cells[1];
        }
        finally { grid.ResumeLayout(); }
        summary.Text = rows.Count + " / " + catalog.Visible.Count();
        Display(grid.CurrentRow?.Tag as QuickTemplate);
    }

    private void Display(QuickTemplate? item)
    {
        loading = true;
        current = item;
        fields.Enabled = duplicate.Enabled = remove.Enabled = item != null;
        restore.Enabled = item != null && catalog.CanRestore(item);
        enabled.Checked = item?.Enabled == true;
        category.Text = item?.Category ?? "";
        shortcut.Text = item?.Shortcut ?? "";
        template.Text = item?.Body ?? "";
        title.Text = item?.Name ?? "";
        description.Text = item?.Description ?? "";
        aliases.Text = item == null ? "" : string.Join(", ", item.Aliases);
        context.SelectedIndex = item == null ? -1 : Array.IndexOf(Contexts, item.Context);
        loading = false;
    }

    private void Changed()
    {
        if (loading || current == null) return;
        current.Enabled = enabled.Checked;
        current.Name = title.Text;
        current.Shortcut = shortcut.Text.Trim();
        current.Description = description.Text;
        current.Body = template.Text;
        current.Category = category.Text;
        current.Aliases = aliases.Text.Split(',').Select(a => a.Trim()).Where(a => a.Length != 0).ToArray();
        if (context.SelectedIndex >= 0) current.Context = Contexts[context.SelectedIndex];
        if (grid.CurrentRow is { } row && row.Tag == current)
        {
            row.Cells[0].Value = current.Enabled;
            row.Cells[1].Value = current.Shortcut;
            row.Cells[2].Value = current.Name;
            row.Cells[3].Value = current.Category;
        }
    }

    private void Insert(QuickTemplate? from)
    {
        string name = from == null ? T("Новый сниппет", "New snippet") : from.Name + T(" — копия", " — copy");
        var item = catalog.Add(name, from);
        loading = true;
        search.Clear();
        Filter(item);
        shortcut.Focus();
    }

    private void Delete()
    {
        if (current == null || MessageBox.Show(this, T("Удалить из черновика? Исходный файл сохранится.",
            "Remove from the draft? The source file stays on disk."), current.Name,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        catalog.Delete(current);
        Filter(null);
    }

    private void Restore()
    {
        if (current == null) return;
        string key = current.Original;
        catalog.Restore(current);
        Filter(catalog.Rows.First(t => t.Original == key));
    }
}
