using System.Drawing;
using System.Windows.Forms;

namespace TSqlFormatter.IdeShared;

/// <summary>A resizable editor; closing it never commits a partially edited draft.</summary>
internal sealed class FormattingSettingsWindow : Form
{
    internal FormattingSettingsWindow(FullSettingsControl editor)
    {
        Text = SettingsAppearance.Text("SQL Formatter — настройки", "SQL Formatter — Settings");
        StartPosition = FormStartPosition.CenterParent;
        Font = editor.Font;
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(1280, 860);
        MinimumSize = new Size(1000, 680);
        ShowInTaskbar = false;
        var buttons = new FlowLayoutPanel { Anchor = AnchorStyles.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Padding = new Padding(8) };
        var cancel = new SettingsButton { Text = SettingsAppearance.Text("Закрыть", "Close"), DialogResult = DialogResult.Cancel, AccessibleName = "CloseSettings" };
        var ok = new SettingsButton { Text = SettingsAppearance.Text("Сохранить и закрыть", "Save and close"), AccessibleName = "SaveAndCloseSettings" };
        ok.Click += (_, _) => { if (editor.Save()) DialogResult = DialogResult.OK; };
        buttons.Controls.Add(ok); buttons.Controls.Add(cancel);
        editor.Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(editor, 0, 0); layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
        // Enter in the SQL editor inserts a newline, not acceptance of the dialog.
        CancelButton = cancel;
        FormClosing += (_, _) => editor.StopPreview();
    }
}
