using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;

namespace TSqlFormatter.IdeShared;

/// <summary>Full-document formatting for a Solution Explorer target, independent of editor selection.</summary>
internal static class ExplorerSqlFormatting
{
    internal const int MaxCharacters = 16 * 1024 * 1024;

    internal static bool IsSqlPath(string? path) => !string.IsNullOrEmpty(path) &&
        Path.IsPathRooted(path) && string.Equals(Path.GetExtension(path), ".sql", StringComparison.OrdinalIgnoreCase);

    internal static IReadOnlyList<string> CollectPaths<T>(T root, bool recurse,
        Func<T, IEnumerable<string>> files, Func<T, IEnumerable<T>> children, CancellationToken token) where T : class
    {
        var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<T>();
        var pending = new Stack<T>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            T node = pending.Pop();
            if (!visited.Add(node)) continue;
            foreach (string path in files(node))
                if (IsSqlPath(path) && !Directory.Exists(path)) paths.Add(Path.GetFullPath(path));
            if (recurse)
                foreach (T child in children(node)) pending.Push(child);
        }
        return paths.ToArray();
    }

    internal static IReadOnlyList<string> DirectoryPaths(string directory, CancellationToken token)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Directory links are not traversed.");
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            foreach (string entry in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                token.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                else if (IsSqlPath(entry)) files.Add(Path.GetFullPath(entry));
            }
        }
        return files;
    }

    internal static FormatResult Format(string path, string source, FormattingOptions defaults, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (source.Length > MaxCharacters) throw new IOException("SQL input exceeds 16 Mi characters.");
        var config = new SqlFormatterConfigurationResolver().ResolveForSqlFile(path, defaults);
        if (!config.Succeeded) throw new InvalidOperationException(config.Diagnostics[0].Code + ": " + config.Diagnostics[0].Message);
        var result = new ScriptDomSqlFormatter().Format(source, config.Options!, FormatRequest.ForFile(path), token);
        var error = result.Diagnostics.FirstOrDefault(d => d.Severity == FormatterDiagnosticSeverity.Error);
        if (!result.ParseSucceeded || error != null)
            throw new InvalidOperationException(error == null ? "SQL could not be parsed." : error.Code + ": " + error.Message);
        return result;
    }
}

/// <summary>A closed file snapshot, preserving Unicode encoding and rejecting stale disk writes.</summary>
internal sealed class ExplorerSqlFile
{
    private const int MaxBytes = 64 * 1024 * 1024;
    private readonly string path;
    private readonly byte[] original;
    private readonly Encoding encoding;

    private ExplorerSqlFile(string path, byte[] original, Encoding encoding)
    {
        this.path = path;
        this.original = original;
        this.encoding = encoding;
        int preambleLength = encoding.GetPreamble().Length;
        Text = encoding.GetString(original, preambleLength, original.Length - preambleLength);
        if (Text.Length > ExplorerSqlFormatting.MaxCharacters) throw new IOException("SQL input exceeds 16 Mi characters.");
        if (Text.IndexOf('\0') >= 0) throw new IOException("SQL file contains NUL characters or has an unsupported encoding.");
    }

    internal string Text { get; }

    internal static ExplorerSqlFile Read(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("SQL file is a filesystem link.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxBytes) throw new IOException("SQL input exceeds 64 MiB.");
        var bytes = new byte[(int)stream.Length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int count = stream.Read(bytes, offset, bytes.Length - offset);
            if (count == 0) throw new IOException("SQL file changed while being read.");
            offset += count;
        }
        var encodings = new Encoding[] { new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
            new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true), new UTF8Encoding(true, true) };
        var encoding = encodings.FirstOrDefault(candidate => bytes.Take(candidate.GetPreamble().Length).SequenceEqual(candidate.GetPreamble()))
            ?? new UTF8Encoding(false, true);
        return new ExplorerSqlFile(path, bytes, encoding);
    }

    internal void Replace(string text, CancellationToken token)
    {
        if (string.Equals(Text, text, StringComparison.Ordinal)) return;
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, ".tsqlformat-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, encoding)) writer.Write(text);
            token.ThrowIfCancellationRequested();
            if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("SQL file is read-only or is a filesystem link.");

            // Deny in-place writers while checking the original bytes and replacing the file.
            using var current = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (current.Length != original.Length) throw new IOException("SQL file changed during formatting.");
            var buffer = new byte[8192];
            int offset = 0;
            while (offset < original.Length)
            {
                int count = current.Read(buffer, 0, Math.Min(buffer.Length, original.Length - offset));
                if (count == 0) throw new IOException("SQL file changed during formatting.");
                for (int index = 0; index < count; index++)
                    if (buffer[index] != original[offset + index]) throw new IOException("SQL file changed during formatting.");
                offset += count;
            }
            token.ThrowIfCancellationRequested();
            File.Replace(temporary, path, null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
