using System;
using System.IO;
using TSqlFormatter.Core.Snippets;

namespace TSqlFormatter.Ssms;

/// <summary>Keep ordinary Tab presses free of directory scans and JSON parsing.</summary>
internal sealed class QuickSqlShortcuts : IDisposable
{
    private readonly SnippetStore store = new();
    private FileSystemWatcher? watcher;
    private SnippetShortcuts? current;
    private volatile bool dirty = true;

    internal SnippetShortcuts Get()
    {
        if (current != null && !dirty) return current;
        if (watcher == null)
        {
            try
            {
                Directory.CreateDirectory(SnippetStore.DefaultUserDirectory);
                watcher = new FileSystemWatcher(SnippetStore.DefaultUserDirectory, "*.json");
                watcher.Created += Invalidate;
                watcher.Changed += Invalidate;
                watcher.Deleted += Invalidate;
                watcher.Renamed += Invalidate;
                watcher.Error += Invalidate;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                watcher = null;
            }
        }
        dirty = watcher == null;
        return current = new SnippetShortcuts(store.Load());
    }

    private void Invalidate(object sender, EventArgs args) => dirty = true;

    public void Dispose() => watcher?.Dispose();
}
