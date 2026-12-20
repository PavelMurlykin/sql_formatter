using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using TSqlFormatter.Configuration;

namespace TSqlFormatter.IdeShared;

internal sealed class EnvironmentRulesControl : UserControl
{
    private static readonly string[] kinds = SqlEnvironmentConfiguration.OrderedKinds.Select(kind => kind.ToString().ToUpperInvariant()).ToArray();
    private bool sortPending;
    private readonly DataGridView grid = new()
    {
        Width = 820, Height = 180, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AutoGenerateColumns = false, RowHeadersVisible = false, MultiSelect = false,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, AccessibleName = "EnvironmentRules"
    };
    internal EnvironmentRulesControl()
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false };
        Controls.Add(flow);
        flow.Controls.Add(new Label { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold),
            Margin = new Padding(0, 18, 0, 8), AccessibleName = "EnvironmentRulesTitle",
            Text = T("Окружения", "Environments") });
        flow.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(820, 0), Text = T(
            "Все заполненные условия строки должны совпасть (подстроки без учёта регистра). При пересечении: PROD > PREPROD > INT > TEST > DEV. Без совпадений — окружение не определено.",
            "All filled fields in a row must match (case-insensitive substrings). Overlap: PROD > PREPROD > INT > TEST > DEV. No match means unknown environment.") });
        var kind = new DataGridViewComboBoxColumn { Name = "Environment", HeaderText = T("Окружение", "Environment"),
            MinimumWidth = 105, FillWeight = 85, SortMode = DataGridViewColumnSortMode.Programmatic };
        kind.Items.AddRange(kinds); grid.Columns.Add(kind);
        grid.Columns.Add("Server", T("Сервер содержит", "Server contains"));
        grid.Columns.Add("Database", T("База содержит", "Database contains"));
        grid.Columns.Add("Document", T("Путь / moniker содержит", "Path / moniker contains"));
        foreach (DataGridViewColumn column in grid.Columns.Cast<DataGridViewColumn>().Skip(1))
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            column.MinimumWidth = 100;
        }
        var color = new DataGridViewButtonColumn { Name = "Color", HeaderText = T("Цвет", "Color"),
            FlatStyle = FlatStyle.Flat, MinimumWidth = 100, FillWeight = 85, SortMode = DataGridViewColumnSortMode.NotSortable,
            ToolTipText = T("Выбрать цвет из палитры", "Choose a color from the palette") };
        grid.Columns.Add(color);
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != color.Index || e.Value is not string hex || hex.Length != 7) return;
            var shade = ColorTranslator.FromHtml(hex);
            e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = shade;
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = shade.GetBrightness() < 0.5f ? Color.White : Color.Black;
        };
        grid.CellContentClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != color.Index) return;
            var cell = grid.Rows[e.RowIndex].Cells[color.Index];
            using var palette = new ColorDialog { Color = ColorTranslator.FromHtml((string)cell.Value), FullOpen = true };
            if (palette.ShowDialog(this) == DialogResult.OK)
                cell.Value = $"#{palette.Color.R:X2}{palette.Color.G:X2}{palette.Color.B:X2}";
        };
        grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != kind.Index || grid.Rows[e.RowIndex].Cells[0].Value is not string label) return;
            var row = grid.Rows[e.RowIndex];
            if (row.Tag is string previous && previous != label)
            {
                if (Equals(row.Cells[4].Value, DefaultColor(previous))) row.Cells[4].Value = DefaultColor(label);
                sortPending = true;
            }
            row.Tag = label;
        };
        grid.SortCompare += (_, e) =>
        {
            e.SortResult = Array.IndexOf(kinds, e.CellValue1).CompareTo(Array.IndexOf(kinds, e.CellValue2));
            if (e.SortResult == 0) e.SortResult = e.RowIndex1.CompareTo(e.RowIndex2);
            e.Handled = true;
        };
        grid.CellEndEdit += (_, _) =>
        {
            if (sortPending && grid.IsHandleCreated)
                grid.BeginInvoke(new Action(() =>
                {
                    if (grid.IsDisposed || grid.IsCurrentCellInEditMode || !sortPending) return;
                    sortPending = false;
                    grid.Sort(kind, ListSortDirection.Ascending);
                }));
        };
        grid.DataError += (_, args) => { args.ThrowException = false; };
        flow.Controls.Add(grid);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var add = new SettingsButton { Text = T("Добавить правило", "Add rule"), AccessibleName = "AddEnvironmentRule" };
        add.Click += (_, _) =>
        {
            if (grid.Rows.Count >= 100) return;
            int index = grid.Rows.Cast<DataGridViewRow>().Count(row => Equals(row.Cells[0].Value, "DEV"));
            grid.Rows.Insert(index, "DEV", "", "", "", SqlEnvironmentRule.DefaultColor(SqlEnvironmentKind.Dev));
            grid.Rows[index].Tag = "DEV";
            grid.CurrentCell = grid.Rows[index].Cells[1]; grid.BeginEdit(true);
        };
        var remove = new SettingsButton { Text = T("Удалить выбранное", "Remove selected"), AccessibleName = "RemoveEnvironmentRule" };
        remove.Click += (_, _) => { if (grid.CurrentRow != null) grid.Rows.Remove(grid.CurrentRow); };
        buttons.Controls.Add(add); buttons.Controls.Add(remove); flow.Controls.Add(buttons);
    }
    internal void LoadSettings(SqlEnvironmentConfiguration settings)
    {
        grid.Rows.Clear();
        foreach (var rule in settings.Rules)
        {
            int index = grid.Rows.Add(rule.Label, rule.ServerContains, rule.DatabaseContains, rule.DocumentContains, rule.Color);
            grid.Rows[index].Tag = rule.Label;
        }
        sortPending = false;
    }
    internal SqlEnvironmentConfiguration Settings
    {
        get
        {
            if (!grid.EndEdit()) throw new ArgumentException(T("Завершите редактирование правила окружения.", "Finish editing the environment rule."));
            var rules = grid.Rows.Cast<DataGridViewRow>().Select(row =>
            {
                try
                {
                    string Cell(int index) => Convert.ToString(row.Cells[index].Value) ?? "";
                    int index = Array.IndexOf(kinds, Cell(0));
                    var kind = index >= 0 ? SqlEnvironmentConfiguration.OrderedKinds[index] : SqlEnvironmentKind.Unknown;
                    return new SqlEnvironmentRule(kind, Cell(1), Cell(2), Cell(3), Cell(4));
                }
                catch (ArgumentException ex)
                {
                    throw new ArgumentException(string.Format(T(
                        "Правило окружения {0}: выберите окружение и цвет, укажите хотя бы одно условие (до 1024 символов).",
                        "Environment rule {0}: choose an environment and color, enter at least one match field (up to 1024 characters)."), row.Index + 1), ex);
                }
            }).ToArray();
            return new(rules);
        }
    }
    private static string DefaultColor(string label) => SqlEnvironmentRule.DefaultColor(SqlEnvironmentConfiguration.OrderedKinds[Array.IndexOf(kinds, label)]);
    private static string T(string ru, string en) => SettingsAppearance.Text(ru, en);
}
