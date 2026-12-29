using System;
using System.IO;
using TSqlFormatter.Configuration;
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
    private QuickSqlSettings? previous;

    internal SnippetShortcuts Get(bool allowData, QuickSqlSettings settings)
    {
        if (current != null && !dirty && includeData == allowData && ReferenceEquals(previous, settings)) return current;
        previous = settings;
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
        // The legacy General switch can be edited without replacing the advanced settings object.
        var effective = settings;
        if (settings.DataSnippets != allowData)
        {
            effective = settings.Copy();
            effective.DataSnippets = allowData;
        }
        return current = new SnippetShortcuts(effective.Available(store.Load()), settings.IgnoreCase);
    }

    internal void Reset() => dirty = true;
    private void Invalidate(object sender, EventArgs args) => Reset();

    public void Dispose() => watcher?.Dispose();
}
