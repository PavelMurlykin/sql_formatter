using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Operations;
using Microsoft.VisualStudio.TextManager.Interop;
using Microsoft.VisualStudio.Threading;
using TSqlFormatter.Core.Formatting;
using Task = System.Threading.Tasks.Task;

namespace TSqlFormatter.IdeShared;

/// <summary>Solution Explorer commands shared by the VS and SSMS project-system adapters.</summary>
internal sealed class ExplorerFormattingCommand
{
    private enum TargetKind { File, Folder, Project }

    private readonly EnvDTE.DTE? dte;
    private readonly IVsRunningDocumentTable? documents;
    private readonly IVsEditorAdaptersFactoryService? adapters;
    private readonly ITextUndoHistoryRegistry? undoRegistry;
    private readonly JoinableTaskFactory factory;
    private readonly CancellationToken token;
    private readonly Func<FormattingOptions> defaults;
    private readonly Action<string, bool> report;
    private readonly Action<string> log;
    private bool running;

    internal ExplorerFormattingCommand(OleMenuCommandService commands, Guid commandSet, EnvDTE.DTE? dte,
        IVsRunningDocumentTable? documents, IVsEditorAdaptersFactoryService? adapters, ITextUndoHistoryRegistry? undoRegistry,
        JoinableTaskFactory factory, CancellationToken token, Func<FormattingOptions> defaults,
        Action<string, bool> report, Action<string> log)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.dte = dte;
        this.documents = documents;
        this.adapters = adapters;
        this.undoRegistry = undoRegistry;
        this.factory = factory;
        this.token = token;
        this.defaults = defaults;
        this.report = report;
        this.log = log;
        Add(commands, commandSet, 0x02A0, TargetKind.File, "Форматировать этот файл", "Format this file");
        Add(commands, commandSet, 0x02A1, TargetKind.Folder, "Форматировать все файлы в этой папке", "Format all files in this folder");
        Add(commands, commandSet, 0x02A2, TargetKind.Project, "Форматировать все файлы в этом проекте", "Format all files in this project");
    }

    private void Add(OleMenuCommandService commands, Guid commandSet, int id, TargetKind kind, string ru, string en)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var command = new OleMenuCommand((_, _) => factory.RunAsync(() => RunAsync(kind)).FileAndForget("TSqlFormatter/ExplorerFormatting"),
            new CommandID(commandSet, id));
        command.BeforeQueryStatus += (_, _) =>
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            command.Text = SettingsAppearance.Text(ru, en);
            command.Visible = ReadSelection()?.Kind == kind;
            command.Enabled = command.Visible && !running && documents != null && adapters != null && undoRegistry != null;
        };
        commands.AddCommand(command);
    }

    private async Task RunAsync(TargetKind kind)
    {
        await factory.SwitchToMainThreadAsync(token);
        if (running) return;
        var selected = ReadSelection();
        if (selected == null || selected.Kind != kind || documents == null || adapters == null || undoRegistry == null) return;
        running = true;
        int saved = 0, edited = 0, unchanged = 0;
        var failures = new List<string>();
        try
        {
            var options = defaults();
            var paths = ExplorerSqlFormatting.CollectPaths(selected.Node, kind != TargetKind.File, Files, Children, token);
            if (selected.Directory is { } directory)
            {
                var diskPaths = await Task.Run(() => ExplorerSqlFormatting.DirectoryPaths(directory, token), token);
                paths = paths.Concat(diskPaths).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            await factory.SwitchToMainThreadAsync(token);
            if (paths.Count == 0)
            {
                report(SettingsAppearance.Text("В выбранном узле нет SQL-файлов.", "The selected node contains no SQL files."), false);
                return;
            }

            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var buffer = RunningBuffer(path);
                    if (buffer != null)
                    {
                        var snapshot = buffer.CurrentSnapshot;
                        if (snapshot.Length > ExplorerSqlFormatting.MaxCharacters) throw new IOException("SQL input exceeds 16 Mi characters.");
                        string source = snapshot.GetText();
                        var formatted = await Task.Run(() => ExplorerSqlFormatting.Format(path, source, options, token), token);
                        await factory.SwitchToMainThreadAsync(token);
                        LogDiagnostics(path, formatted);
                        if (formatted.Text == source) { unchanged++; continue; }
                        if (!ReferenceEquals(RunningBuffer(path), buffer) || !ReferenceEquals(buffer.CurrentSnapshot, snapshot))
                            throw new IOException("The open SQL document changed during formatting.");
                        ApplyBuffer(buffer, snapshot, formatted.Text);
                        edited++;
                    }
                    else
                    {
                        var result = await Task.Run(() =>
                        {
                            var file = ExplorerSqlFile.Read(path);
                            return (File: file, Formatted: ExplorerSqlFormatting.Format(path, file.Text, options, token));
                        }, token);
                        await factory.SwitchToMainThreadAsync(token);
                        LogDiagnostics(path, result.Formatted);
                        if (result.Formatted.Text == result.File.Text) { unchanged++; continue; }
                        if (RunningBuffer(path) != null) throw new IOException("The SQL document was opened during formatting.");
                        result.File.Replace(result.Formatted.Text, token);
                        saved++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    await factory.SwitchToMainThreadAsync(token);
                    string failure = path + ": " + ex.Message;
                    failures.Add(failure);
                    log(failure);
                }
            }

            string summary = string.Format(SettingsAppearance.Text(
                "SQL-файлов: {0}. Сохранено на диске: {1}. Изменено в редакторах (требуется сохранить): {2}. Без изменений: {3}. Ошибок: {4}.",
                "SQL files: {0}. Saved to disk: {1}. Edited in open editors (save required): {2}. Unchanged: {3}. Errors: {4}."),
                paths.Count, saved, edited, unchanged, failures.Count);
            if (failures.Count > 0) summary += Environment.NewLine + string.Join(Environment.NewLine, failures.Take(5));
            report(summary, failures.Count > 0);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await factory.SwitchToMainThreadAsync();
            report(SettingsAppearance.Text("Форматирование из Solution Explorer не завершено: ", "Solution Explorer formatting incomplete: ") + ex.Message, true);
        }
        finally { running = false; }
    }

    private ITextBuffer? RunningBuffer(string path)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        IntPtr pointer = IntPtr.Zero;
        try
        {
            object? data;
            if (documents is IVsRunningDocumentTable4 modern)
            {
                if (!modern.IsMonikerValid(path)) return null;
                data = modern.GetDocumentData(modern.GetDocumentCookie(path));
            }
            else
            {
                documents!.FindAndLockDocument((uint)_VSRDTFLAGS.RDT_NoLock, path, out _, out _, out pointer, out uint cookie);
                if (cookie == VSConstants.VSCOOKIE_NIL && pointer == IntPtr.Zero) return null;
                data = pointer == IntPtr.Zero ? null : Marshal.GetObjectForIUnknown(pointer);
            }
            var vsBuffer = data as IVsTextBuffer;
            if (vsBuffer == null && data is IVsTextBufferProvider provider &&
                ErrorHandler.Succeeded(provider.GetTextBuffer(out IVsTextLines lines))) vsBuffer = lines;
            return vsBuffer != null && adapters!.GetDocumentBuffer(vsBuffer) is { } buffer
                ? buffer : throw new IOException("The open SQL document has no editable text buffer.");
        }
        finally { if (pointer != IntPtr.Zero) Marshal.Release(pointer); }
    }

    private void ApplyBuffer(ITextBuffer buffer, ITextSnapshot original, string replacement)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        using var transaction = undoRegistry!.RegisterHistory(buffer).CreateTransaction("Format T-SQL Document");
        using var edit = buffer.CreateEdit();
        if (!edit.Replace(new Span(0, original.Length), replacement))
            throw new IOException("The open SQL document is read-only.");
        if (ReferenceEquals(edit.Apply(), original)) throw new IOException("The open SQL document could not be edited.");
        transaction.Complete();
    }

    private void LogDiagnostics(string path, FormatResult result)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        foreach (var diagnostic in result.Diagnostics)
            log(path + ": " + diagnostic.Code + ": " + diagnostic.Message);
    }

    private Selection? ReadSelection()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            if (dte?.SelectedItems is not { Count: 1 } items) return null;
            var selection = items.Item(1);
            EnvDTE.ProjectItem? item;
            try { item = selection.ProjectItem; }
            catch (Exception ex) when (ex is COMException or NotImplementedException) { item = null; }
            if (item != null)
            {
                if (SubProject(item) is { } subProject) return ProjectSelection(subProject);
                var paths = ItemPaths(item);
                string? directory = paths.FirstOrDefault(Directory.Exists);
                if (directory != null || IsFolder(item.Kind)) return new Selection(TargetKind.Folder, item, directory);
                if (paths.FirstOrDefault(ExplorerSqlFormatting.IsSqlPath) is { } sqlPath) return new Selection(TargetKind.File, sqlPath);
                // Some project systems use custom item kinds for their logical folders.
                if (item.ProjectItems != null) return new Selection(TargetKind.Folder, item);
                return null;
            }
            return selection.Project is { } project ? ProjectSelection(project) : null;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or NotImplementedException) { return null; }
    }

    private static Selection ProjectSelection(EnvDTE.Project project)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        string kind = project.Kind;
        bool folder = string.Equals(kind, EnvDTE80.ProjectKinds.vsProjectKindSolutionFolder, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(kind, EnvDTE.Constants.vsProjectKindSolutionItems, StringComparison.OrdinalIgnoreCase);
        return new Selection(folder ? TargetKind.Folder : TargetKind.Project, project);
    }

    private static bool IsFolder(string kind) => string.Equals(kind, EnvDTE.Constants.vsProjectItemKindPhysicalFolder, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(kind, EnvDTE.Constants.vsProjectItemKindVirtualFolder, StringComparison.OrdinalIgnoreCase);

    private static EnvDTE.Project? SubProject(EnvDTE.ProjectItem item)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try { return item.SubProject; }
        catch (Exception ex) when (ex is COMException or NotImplementedException) { return null; }
    }

    private static IReadOnlyList<string> ItemPaths(EnvDTE.ProjectItem item)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var paths = new List<string>();
        try
        {
            int count = item.FileCount;
            for (int index = 1; index <= count; index++)
            {
                string path = item.FileNames[(short)index];
                if (!string.IsNullOrEmpty(path) && Path.IsPathRooted(path)) paths.Add(path);
            }
        }
        catch (Exception ex) when (ex is COMException or NotImplementedException) { }
        if (paths.Count == 0)
        {
            try
            {
                if (item.Properties?.Item("FullPath")?.Value is string path && Path.IsPathRooted(path)) paths.Add(path);
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or NotImplementedException) { }
        }
        return paths;
    }

    private static IEnumerable<string> Files(object node)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (node is string path) return new[] { path };
        return node is EnvDTE.ProjectItem item ? ItemPaths(item) : Array.Empty<string>();
    }

    private static IEnumerable<object> Children(object node)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (node is EnvDTE.ProjectItem item && SubProject(item) is { } project) return new object[] { project };
        var children = new List<object>();
        EnvDTE.ProjectItems? items;
        if (node is EnvDTE.Project parent) items = parent.ProjectItems;
        else
        {
            try { items = ((EnvDTE.ProjectItem)node).ProjectItems; }
            catch (Exception ex) when (ex is COMException or NotImplementedException) { return children; }
        }
        if (items != null) foreach (EnvDTE.ProjectItem child in items) children.Add(child);
        return children;
    }

    private sealed class Selection
    {
        internal Selection(TargetKind kind, object node, string? directory = null) { Kind = kind; Node = node; Directory = directory; }
        internal TargetKind Kind { get; }
        internal object Node { get; }
        internal string? Directory { get; }
    }
}
