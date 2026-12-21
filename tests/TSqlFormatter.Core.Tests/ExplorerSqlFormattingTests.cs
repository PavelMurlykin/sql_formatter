using System.Text;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.IdeShared;

namespace TSqlFormatter.Core.Tests;

public sealed class ExplorerSqlFormattingTests
{
    [Fact]
    public void Project_and_folder_selection_walk_all_nested_nodes_once_and_file_selection_is_local()
    {
        using var tree = new TemporaryTree();
        var first = new Node(tree.Write("root.sql"));
        var second = new Node(tree.Write("nested/deep/second.SQL"));
        var unrelated = new Node(tree.Write("nested/notes.txt"));
        var folder = new Node(null, second, unrelated);
        var project = new Node(null, first, folder, new Node(null, second));
        var collect = (Node node, bool recurse) => ExplorerSqlFormatting.CollectPaths(node, recurse,
            n => n.Path == null ? Array.Empty<string>() : new[] { n.Path }, n => n.Children, CancellationToken.None);
        Assert.Equal(new[] { second.Path!, first.Path! }.OrderBy(path => path, StringComparer.OrdinalIgnoreCase), collect(project, true));
        Assert.Equal(new[] { second.Path! }, collect(folder, true));
        Assert.Equal(new[] { first.Path! }, collect(first, false));
        Assert.Empty(collect(unrelated, false));
        Assert.Equal(new[] { second.Path!, first.Path! }.OrderBy(path => path, StringComparer.OrdinalIgnoreCase),
            ExplorerSqlFormatting.DirectoryPaths(tree.Root, CancellationToken.None).OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("utf8")]
    [InlineData("utf8-bom")]
    [InlineData("utf16-le")]
    [InlineData("utf16-be")]
    [InlineData("utf32-le")]
    [InlineData("utf32-be")]
    public void Closed_files_are_formatted_with_per_file_settings_and_preserve_encoding(string kind)
    {
        using var tree = new TemporaryTree();
        var encoding = kind switch
        {
            "utf8-bom" => new UTF8Encoding(true, true),
            "utf16-le" => new UnicodeEncoding(false, true, true),
            "utf16-be" => new UnicodeEncoding(true, true, true),
            "utf32-le" => new UTF32Encoding(false, true, true),
            "utf32-be" => new UTF32Encoding(true, true, true),
            _ => (Encoding)new UTF8Encoding(false, true)
        };
        tree.Write(".editorconfig", "root=true\n[*.sql]\nend_of_line=lf\ninsert_final_newline=true");
        var path = tree.Write("nested/query.sql", "select N'пример';", encoding);
        var snapshot = ExplorerSqlFile.Read(path);
        string formatted = ExplorerSqlFormatting.Format(path, snapshot.Text, FormattingOptions.Default, CancellationToken.None).Text;
        Assert.Equal("SELECT N'пример';\n", formatted);
        snapshot.Replace(formatted, CancellationToken.None);
        Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes(formatted)), File.ReadAllBytes(path));
        Assert.Equal(formatted, ExplorerSqlFile.Read(path).Text);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, ".tsqlformat-*.tmp"));
    }

    [Fact]
    public void Invalid_sql_and_stale_file_snapshots_are_not_written()
    {
        using var tree = new TemporaryTree();
        var invalid = tree.Write("invalid.sql", "SELECT FROM;");
        Assert.Throws<InvalidOperationException>(() => ExplorerSqlFormatting.Format(invalid, ExplorerSqlFile.Read(invalid).Text,
            FormattingOptions.Default, CancellationToken.None));
        Assert.Equal("SELECT FROM;", File.ReadAllText(invalid));
        var path = tree.Write("query.sql");
        var snapshot = ExplorerSqlFile.Read(path);
        File.WriteAllText(path, "select 2;");
        Assert.Throws<IOException>(() => snapshot.Replace("SELECT 1;", CancellationToken.None));
        Assert.Equal("select 2;", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(tree.Root, ".tsqlformat-*.tmp"));
        var invalidEncoding = tree.Write("bad-encoding.sql");
        File.WriteAllBytes(invalidEncoding, new byte[] { 0xFF, 0xAA });
        Assert.Throws<DecoderFallbackException>(() => ExplorerSqlFile.Read(invalidEncoding));
    }

    private sealed record Node(string? Path, params Node[] Children);

    private sealed class TemporaryTree : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("tsqlformatter-explorer-").FullName;
        internal string Write(string relative, string text = "select 1;", Encoding? encoding = null)
        {
            string path = Path.GetFullPath(Path.Combine(Root, relative));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
            return path;
        }
        public void Dispose() => Directory.Delete(Root, true);
    }
}
