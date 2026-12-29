using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using TSqlFormatter.Core.Metadata;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Ssms;

internal sealed class JoinPicker : Form
{
    private readonly ListView choices = new()
    {
        Dock = DockStyle.Fill, FullRowSelect = true, MultiSelect = false, View = View.Details,
        HeaderStyle = ColumnHeaderStyle.Nonclickable, HideSelection = false
    };
    private readonly TextBox preview = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical
    };
    private readonly Button insert = new() { AutoSize = true, DialogResult = DialogResult.OK };
    private readonly ListViewItem[] rows;

    internal JoinPicker(IReadOnlyList<JoinSuggestion> suggestions)
    {
        string Label(string ru, string en) => SettingsAppearance.Text(ru, en);
        Text = Label("Выберите условие JOIN", "Choose JOIN condition");
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        MinimumSize = new Size(640, 380);
        ClientSize = new Size(824, 412);
        Padding = new Padding(12);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var search = new TextBox { Dock = DockStyle.Fill, AccessibleName = Label("Поиск по условию или связи", "Filter conditions or relationships") };
        var filter = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2 };
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filter.Controls.Add(new Label { AutoSize = true, Text = search.AccessibleName, Anchor = AnchorStyles.Left });
        filter.Controls.Add(search);
        root.Controls.Add(filter, 0, 0);

        choices.AccessibleName = Text;
        choices.Columns.Add(Label("Условие", "Condition"), 420);
        choices.Columns.Add(Label("Источник", "Source"), 146);
        choices.Columns.Add(Label("Ключ, правило или типы", "Key, rule or types"), 201);
        var items = new List<ListViewItem>();
        foreach (var item in suggestions)
        {
            string source = item.Origin switch
            {
                JoinOrigin.ForeignKey => Label("Внешний ключ", "Foreign key"),
                JoinOrigin.UntrustedKey => Label("Непроверенный FK", "Untrusted FK"),
                JoinOrigin.Rule => Label("Правило", "Rule"),
                _ => Label("Имя и тип", "Name and type")
            };
            items.Add(new ListViewItem(new[] { item.Condition.TrimStart(), source, item.Label }) { Tag = item });
        }
        rows = items.ToArray();
        root.Controls.Add(choices, 0, 1);
        preview.AccessibleName = Label("Условие для вставки", "Condition to insert");
        root.Controls.Add(new Label { AutoSize = true, Text = preview.AccessibleName }, 0, 2);
        root.Controls.Add(preview, 0, 3);

        insert.Text = Label("Вставить", "Insert");
        var cancel = new Button { AutoSize = true, Text = Label("Отмена", "Cancel"), DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.Add(cancel);
        actions.Controls.Add(insert);
        root.Controls.Add(actions, 0, 4);
        Controls.Add(root);
        AcceptButton = insert;
        CancelButton = cancel;

        choices.SelectedIndexChanged += (_, _) => UpdatePreview();
        choices.DoubleClick += (_, _) => { if (insert.Enabled) insert.PerformClick(); };
        search.TextChanged += (_, _) => Filter(search.Text.Trim());
        search.KeyDown += (_, e) =>
        {
            int move = e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : 0;
            if (move == 0 || choices.Items.Count == 0) return;
            e.SuppressKeyPress = true;
            int current = choices.SelectedIndices.Count == 0 ? 0 : choices.SelectedIndices[0];
            SelectRow(Math.Max(0, Math.Min(choices.Items.Count - 1, current + move)));
        };
        Shown += (_, _) => { Filter(""); choices.Focus(); };
    }

    internal string? Condition => choices.SelectedItems.Count == 1
        ? ((JoinSuggestion)choices.SelectedItems[0].Tag).Condition : null;

    private void Filter(string term)
    {
        choices.BeginUpdate();
        try
        {
            choices.Items.Clear();
            foreach (var row in rows)
            {
                foreach (ListViewItem.ListViewSubItem cell in row.SubItems)
                {
                    if (cell.Text.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    choices.Items.Add(row);
                    break;
                }
            }
        }
        finally { choices.EndUpdate(); }
        if (choices.Items.Count > 0) SelectRow(0);
        UpdatePreview();
    }

    private void SelectRow(int index)
    {
        var row = choices.Items[index];
        row.Focused = row.Selected = true;
        row.EnsureVisible();
    }

    private void UpdatePreview()
    {
        preview.Text = Condition?.TrimStart() ?? "";
        insert.Enabled = Condition != null;
    }
}
