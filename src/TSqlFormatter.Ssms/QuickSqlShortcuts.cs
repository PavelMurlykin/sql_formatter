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

    private bool includeData;

    internal SnippetShortcuts Get(bool allowData)
    {
        if (current != null && !dirty && includeData == allowData) return current;
        includeData = allowData;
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
        return current = new SnippetShortcuts(System.Linq.Enumerable.Where(store.Load(), s => allowData || !s.ChangesData));
    }

    internal void Reset() => dirty = true;
    private void Invalidate(object sender, EventArgs args) => Reset();

    public void Dispose() => watcher?.Dispose();
}
