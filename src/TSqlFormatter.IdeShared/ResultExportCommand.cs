using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;
using static TSqlFormatter.IdeShared.SettingsAppearance;

namespace TSqlFormatter.IdeShared;

internal static class ResultExportCommand
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    internal static void Register(OleMenuCommandService commands, Guid commandSet, Action<string, bool> notify)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var menu = new OleMenuCommand((_, _) => { }, new CommandID(commandSet, 0x1070));
        menu.BeforeQueryStatus += (_, _) => menu.Text = SettingsAppearance.Text("Сохранить как", "Save As");
        commands.AddCommand(menu);
        Add(0x02B0, ExportFormat.Xlsx, "Excel (*.xlsx)…");
        Add(0x02B1, ExportFormat.Json, "JSON (*.json)…");
        Add(0x02B2, ExportFormat.Xml, "XML (*.xml)…");

        void Add(int id, ExportFormat format, string label)
        {
            var command = new OleMenuCommand((_, _) => Execute(format, label, notify), new CommandID(commandSet, id));
            command.BeforeQueryStatus += (_, _) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                command.Enabled = FocusedResult() != null;
            };
            commands.AddCommand(command);
        }
    }

    private static object? FocusedResult()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            for (var control = Control.FromChildHandle(GetFocus()); control != null; control = control.Parent)
            {
                if (control.GetType().Name != "GridResultsGrid") continue;
                object? storage = ResultGridReader.Property(control, "GridStorage");
                return ResultGridReader.Ready(storage) ? storage : null;
            }
        }
        catch (Exception) { /* Control disposed or incompatible SQL editor. */ }
        return null;
    }

    private static void Execute(ExportFormat format, string label, Action<string, bool> notify)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            object? storage = FocusedResult();
            if (storage == null) throw new InvalidOperationException();
            var reader = new ResultGridReader(storage);
            string extension = format.ToString().ToLowerInvariant();
            using var dialog = new SaveFileDialog
            {
                Title = Text("Сохранить как", "Save As"),
                Filter = label.TrimEnd('…') + "|*." + extension,
                DefaultExt = extension,
                FileName = "Result_1." + extension,
                OverwritePrompt = true,
                RestoreDirectory = true
            };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            if (!string.Equals(Path.GetExtension(dialog.FileName), "." + extension, StringComparison.OrdinalIgnoreCase))
            {
                notify(Text("Ожидается расширение .", "Expected file extension .") + extension, true);
                return;
            }
            using var progress = new ExportProgress();
            if (progress.Save(reader, format, dialog.FileName))
                notify(Text("Сохранено строк: ", "Rows saved: ") + reader.Count, false);
        }
        catch (Exception ex)
        {
            string reason = ex switch
            {
                InvalidDataException when format == ExportFormat.Xlsx => Text(
                    "Превышен лимит Excel (32 767 символов в ячейке или 16 384 столбца). Выберите JSON или XML.",
                    "Excel supports up to 32,767 characters per cell and 16,384 columns. Choose JSON or XML."),
                ArgumentException when format == ExportFormat.Xml => Text(
                    "Данные содержат символы, недопустимые в XML. Выберите JSON.",
                    "The data contains characters that XML cannot represent. Choose JSON."),
                IOException or UnauthorizedAccessException => ex.Message,
                _ => Text("Проверьте доступность и типы данных таблицы результатов.",
                    "Check result grid availability and data types.")
            };
            notify(Text("Ошибка экспорта. ", "Export failed. ") + reason, true);
        }
    }

    private sealed class ExportProgress : Form
    {
        private readonly Label status = new() { Dock = DockStyle.Top, Height = 26 };
        private readonly ProgressBar bar = new() { Dock = DockStyle.Top, Maximum = 1000 };
        private readonly Button cancel = new() { Text = SettingsAppearance.Text("Отмена", "Cancel"), AutoSize = true };

        internal ExportProgress()
        {
            Text = SettingsAppearance.Text("Сохранение результатов", "Saving results");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            ClientSize = new Size(390, 118);
            Padding = new Padding(12);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 32 };
            actions.Controls.Add(cancel);
            Controls.AddRange(new Control[] { actions, bar, status });
        }

        internal bool Save(ResultGridReader grid, ExportFormat format, string path)
        {
            using var cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            bool saved = false;
            bool finished = false;
            Exception? failure = null;
            long rows = 0;
            void Cancel()
            {
                cancellation.Cancel();
                cancel.Enabled = false;
            }
            cancel.Click += (_, _) => Cancel();
            FormClosing += (_, e) =>
            {
                if (finished) return;
                e.Cancel = true;
                Cancel();
            };
            IEnumerable<object?[]> Rows()
            {
                while (rows < grid.Count)
                {
                    token.ThrowIfCancellationRequested();
                    var batch = (object?[][])Invoke(new Func<object?[][]>(() =>
                    {
                        var values = grid.ReadBatch(token);
                        rows += values.Length;
                        status.Text = SettingsAppearance.Text("Строки: ", "Rows: ") + rows + " / " + grid.Count;
                        bar.Value = (int)(rows * 1000.0 / grid.Count);
                        return values;
                    }));
                    foreach (var row in batch) yield return row;
                }
            }
            bool Confirm()
            {
                if (!grid.PossibleTruncation) return true;
                return (bool)Invoke(new Func<bool>(() => MessageBox.Show(this, SettingsAppearance.Text(
                    "Значение достигло лимита хранения таблицы. Данные могут быть обрезаны. Сохранить доступные значения?",
                    "A value reached the grid storage limit. Data may be truncated. Save the available values?"),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes));
            }

            async Task WriteAsync()
            {
                try { saved = await Task.Run(() => ResultExport.Save(path, format, grid.Columns, Rows(), Confirm, token), token); }
                catch (OperationCanceledException) { saved = false; }
                catch (Exception ex) { failure = ex; }
                finally
                {
                    finished = true;
                    Close();
                }
            }
            Shown += (_, _) => _ = WriteAsync();
            ShowDialog();
            if (failure != null) throw failure;
            return saved;
        }
    }
}
