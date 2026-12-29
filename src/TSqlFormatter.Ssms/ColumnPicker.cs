using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TSqlFormatter.Core.Snippets;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Ssms;

internal sealed class ColumnPicker : Form
{
    private readonly TextBox search = new() { Dock = DockStyle.Fill };
    private readonly ListView list = new()
    {
        Dock = DockStyle.Fill, CheckBoxes = true, FullRowSelect = true,
        View = View.Details, HideSelection = false, MultiSelect = false
    };
    private readonly CheckBox qualify = new() { AutoSize = true, Checked = true };
    private readonly CheckBox onePerLine = new() { AutoSize = true };
    private readonly Button insert = new() { AutoSize = true, DialogResult = DialogResult.OK };
    private readonly ListViewItem[] rows;
    private readonly HashSet<QuickSqlColumn> selected;
    private bool filtering;

    internal ColumnPicker(IReadOnlyList<QuickSqlColumn> columns, bool stack, bool prefixes = true)
    {
        string Label(string ru, string en) => SettingsAppearance.Text(ru, en);
        Text = Label("Выбор столбцов", "Column Picker");
        AutoScaleMode = AutoScaleMode.Font;
        Font = SystemFonts.MessageBoxFont;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);
        MinimumSize = new Size(640, 380);
        ClientSize = new Size(730, 490);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < root.RowCount; i++)
            root.RowStyles.Add(i == 1 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        var filter = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        search.AccessibleName = Label("Поиск по имени или источнику", "Filter by column or source");
        filter.Controls.Add(new Label { Text = search.AccessibleName, AutoSize = true, Anchor = AnchorStyles.Left });
        filter.Controls.Add(search);
        root.Controls.Add(filter, 0, 0);
        list.AccessibleName = Text;
        list.Columns.Add(Label("Столбец", "Column"), 235);
        list.Columns.Add(Label("Источник", "Source"), 140);
        list.Columns.Add(Label("Тип", "Type"), 148);
        list.Columns.Add(Label("Свойства", "Properties"), 137);
        selected = new HashSet<QuickSqlColumn>(columns);
        rows = columns.Select(c => new ListViewItem(new[] { c.Name, c.Qualifier, c.Type, c.Attributes })
            { Tag = c, Checked = true }).ToArray();
        list.Items.AddRange(rows);
        root.Controls.Add(list, 0, 1);

        var selection = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        void Add(string caption, Func<bool, bool> toggle)
        {
            var button = new Button { Text = caption, AutoSize = true };
            button.Click += (_, _) =>
            {
                list.BeginUpdate();
                try { foreach (ListViewItem row in list.Items) row.Checked = toggle(row.Checked); }
                finally { list.EndUpdate(); }
            };
            selection.Controls.Add(button);
        }
        Add(Label("Выбрать все", "Select all"), _ => true);
        Add(Label("Снять все", "Clear all"), _ => false);
        Add(Label("Инвертировать", "Invert"), value => !value);
        root.Controls.Add(selection, 0, 2);

        var layout = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        qualify.Text = Label("Добавлять псевдоним источника", "Qualify column names");
        onePerLine.Text = Label("Каждый столбец с новой строки", "One column per line");
        qualify.Checked = prefixes;
        onePerLine.Checked = stack;
        layout.Controls.Add(qualify);
        layout.Controls.Add(onePerLine);
        root.Controls.Add(layout, 0, 3);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = Label("Отмена", "Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.Add(cancel);
        actions.Controls.Add(insert);
        root.Controls.Add(actions, 0, 4);
        Controls.Add(root);
        AcceptButton = insert;
        CancelButton = cancel;
        search.TextChanged += (_, _) => Filter();
        list.ItemChecked += (_, e) =>
        {
            if (filtering) return;
            var field = (QuickSqlColumn)e.Item.Tag;
            if (e.Item.Checked) selected.Add(field);
            else selected.Remove(field);
            UpdateCount();
        };
        UpdateCount();
    }

    private void Filter()
    {
        filtering = true;
        list.BeginUpdate();
        try
        {
            var term = search.Text.Trim();
            list.Items.Clear();
            foreach (var row in rows)
            {
                var field = (QuickSqlColumn)row.Tag;
                if ((field.Qualifier + "." + field.Name).IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) continue;
                row.Checked = selected.Contains(field);
                list.Items.Add(row);
            }
        }
        finally { list.EndUpdate(); filtering = false; }
    }

    private void UpdateCount()
    {
        insert.Text = SettingsAppearance.Text("Вставить", "Insert") + " (" + selected.Count + ")";
        insert.Enabled = selected.Count > 0;
    }

    internal string Render(TSqlFormatter.Core.Formatting.FormattingOptions profile, int start)
        => QuickSqlColumn.Render(rows.Select(r => (QuickSqlColumn)r.Tag).Where(selected.Contains),
            qualify.Checked, profile, start, onePerLine.Checked);
}
