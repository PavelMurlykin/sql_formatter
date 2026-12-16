using TSqlFormatter.Cli;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Layout;

namespace TSqlFormatter.Core.Tests;

public sealed class EditorConfigTests
{
    [Theory]
    [InlineData("utf-8-bom", false, true)]
    [InlineData("UTF-8", true, false)]
    [InlineData("utf-8-bom", true, true)]
    [InlineData("unset", true, true)]
    [InlineData("utf-16le", false, false)]
    public async Task Check_and_write_detect_preamble_only_changes(string charset, bool inputBom, bool expectedBom)
    {
        using var tree = new TemporaryTree();
        var path = tree.File("nested", "demo.SQL");
        tree.Write(".editorconfig", "root=true\n[*]\ncharset=utf-8-bom");
        tree.Write("nested", ".editorconfig", $"[*.sql]\ncharset={charset}");
        tree.Write(".tsqlformatter.json", "{\"version\":2,\"general\":{\"finalNewLine\":true}}");
        const string text = "SELECT N'пример';\n";
        var encoding = new System.Text.UTF8Encoding(inputBom);
        await File.WriteAllTextAsync(path, text, encoding);
        var original = await File.ReadAllBytesAsync(path);
        using var output = new StringWriter();
        using var errors = new StringWriter();
        Task<int> Run(params string[] args) =>
            SqlFormatterCli.RunAsync(args, new StringReader(string.Empty), output, errors);
        Assert.Equal(inputBom == expectedBom ? 0 : 1, await Run(path, "--check"));
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        Assert.Equal(0, await Run(path));
        Assert.Equal(text, output.ToString());
        Assert.Equal(0, await Run(path, "--write"));
        var expected = new System.Text.UTF8Encoding(expectedBom);
        Assert.Equal(expected.GetPreamble().Concat(expected.GetBytes(text)).ToArray(), await File.ReadAllBytesAsync(path));
        Assert.Equal(0, await Run(path, "--check"));
        Assert.Empty(errors.ToString());
    }

    [Fact]
    public async Task Batch_checks_only_sql_preambles_and_never_rewrites_invalid_sql()
    {
        using var tree = new TemporaryTree();
        tree.Write(".editorconfig", "root=true\n[*]\ncharset=utf-8-bom");
        var sql = tree.File("queries", "demo.sql");
        tree.Write("queries", "demo.sql", "SELECT 1;");
        tree.Write("queries", "demo.txt", "SELECT 1;");
        using var errors = new StringWriter();
        Task<int> Run(string path, string mode) => SqlFormatterCli.RunAsync(new[] { path, mode },
            new StringReader(string.Empty), TextWriter.Null, errors);
        Assert.Equal(1, await Run(Path.GetDirectoryName(sql)!, "--check"));
        Assert.Contains("Would reformat:", errors.ToString());
        Assert.Equal(0, await Run(Path.GetDirectoryName(sql)!, "--write"));
        Assert.Equal(0, await Run(sql, "--check"));
        Assert.Equal(0, await Run(tree.File("queries", "demo.txt"), "--check"));
        tree.Write("queries", "demo.sql", "SELECT FROM");
        var bytes = await File.ReadAllBytesAsync(sql);
        Assert.Equal(2, await Run(sql, "--write"));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(sql));
    }

    [Fact]
    public void Trailing_whitespace_is_file_scoped_and_excludes_literals_and_comments()
    {
        using var tree = new TemporaryTree();
        tree.Write(".editorconfig", "root=true\n[*]\ntrim_trailing_whitespace=true");
        tree.Write(".tsqlformatter.json", "{\"version\":2,\"general\":{\"lineEnding\":\"crlf\"}}");
        tree.Write("child", ".editorconfig", "[*.sql]\ntrim_trailing_whitespace=unset");
        var resolver = new SqlFormatterConfigurationResolver();
        var options = resolver.ResolveForSqlFile(tree.File("a.sql")).Options!;
        Assert.True(options.General.TrimTrailingWhitespace);
        Assert.False(resolver.ResolveForSqlFile(tree.File("child", "a.sql")).Options!.General.TrimTrailingWhitespace);
        const string sql = "PRINT N'a  \r\n b';  \r\n \t \r\n/* comment  \r\n*/\r\nPRINT 2;  \t";
        var result = new ScriptDomSqlFormatter().Format(sql, options, FormatRequest.ForFile("a.sql"));
        Assert.Empty(result.Diagnostics);
        Assert.Equal("PRINT N'a  \r\n b';\r\n\r\n/* comment  \r\n*/\r\nPRINT 2;", result.Text);
    }

    [Fact]
    public void Applies_supported_sql_sections_and_json_wins_per_property()
    {
        using var tree = new TemporaryTree();
        var sql = tree.File("sql", "query.sql");
        tree.Write(".editorconfig", """
            root = true
            [*]
            end_of_line = crlf
            insert_final_newline = true
            indent_style = tab
            indent_size = 2
            [*.sql]
            indent_style = space
            """);
        tree.Write("sql", ".tsqlformatter.json", """
            {"version":1,"indent":{"size":3}}
            """);

        var result = new SqlFormatterConfigurationResolver().ResolveForSqlFile(sql);

        Assert.True(result.Succeeded);
        Assert.Equal(DocLineEnding.CrLf, result.Options!.General.LineEnding);
        Assert.True(result.Options.General.FinalNewline);
        Assert.False(result.Options.Indent.UseTabs);
        Assert.Equal(3, result.Options.Indent.Size);
    }

    [Fact]
    public void Nearer_file_overrides_parent_and_unset_restores_baseline()
    {
        using var tree = new TemporaryTree();
        var sql = tree.File("sql", "query.sql");
        tree.Write(".editorconfig", """
            root = true
            [*.sql]
            indent_size = 2
            end_of_line = crlf
            """);
        tree.Write("sql", ".editorconfig", """
            [*.sql]
            indent_size = unset
            end_of_line = lf
            """);
        var baseline = FormattingOptions.Default.With(indent: new IndentOptions(6));

        var result = new SqlFormatterConfigurationResolver().ResolveForSqlFile(sql, baseline);

        Assert.True(result.Succeeded);
        Assert.Equal(6, result.Options!.Indent.Size);
        Assert.Equal(DocLineEnding.Lf, result.Options.General.LineEnding);
    }

    [Fact]
    public void Root_marker_stops_parent_editorconfig_search()
    {
        using var tree = new TemporaryTree();
        var sql = tree.File("nested", "query.sql");
        tree.Write(".editorconfig", """
            [*.sql]
            indent_size = 2
            """);
        tree.Write("nested", ".editorconfig", """
            root = true
            [*.sql]
            end_of_line = crlf
            """);

        var result = new SqlFormatterConfigurationResolver().ResolveForSqlFile(sql);

        Assert.True(result.Succeeded);
        Assert.Equal(4, result.Options!.Indent.Size);
        Assert.Equal(DocLineEnding.CrLf, result.Options.General.LineEnding);
    }

    [Fact]
    public void Ignores_unsupported_sections_keys_and_values()
    {
        using var tree = new TemporaryTree();
        var sql = tree.File("query.sql");
        tree.Write(".editorconfig", """
            root = true
            [*.cs]
            indent_size = 2
            [*.sql]
            charset = utf-16le
            indent_size = many
            end_of_line = unknown
            """);

        var result = new SqlFormatterConfigurationResolver().ResolveForSqlFile(sql);

        Assert.True(result.Succeeded);
        Assert.Equal(4, result.Options!.Indent.Size);
        Assert.Equal(DocLineEnding.Lf, result.Options.General.LineEnding);
    }

    [Fact]
    public async Task Cli_file_mode_uses_editorconfig_but_stdin_does_not()
    {
        using var tree = new TemporaryTree();
        var sql = tree.File("query.sql");
        tree.Write("query.sql", "select a from T");
        tree.Write(".editorconfig", """
            root = true
            [*.sql]
            end_of_line = crlf
            insert_final_newline = true
            """);
        using var fileOutput = new StringWriter();
        using var fileError = new StringWriter();

        var exit = await SqlFormatterCli.RunAsync(new[] { sql }, new StringReader(string.Empty),
            fileOutput, fileError);
        using var stdinOutput = new StringWriter();
        var stdinExit = await SqlFormatterCli.RunAsync(Array.Empty<string>(),
            new StringReader("select a from T"), stdinOutput, new StringWriter());

        Assert.Equal(0, exit);
        Assert.Equal("SELECT a\r\nFROM T\r\n", fileOutput.ToString());
        Assert.Equal(string.Empty, fileError.ToString());
        Assert.Equal(0, stdinExit);
        Assert.Equal("SELECT a\nFROM T", stdinOutput.ToString());
    }

    private sealed class TemporaryTree : IDisposable
    {
        public TemporaryTree()
        {
            Root = Path.Combine(Path.GetTempPath(), $"tsqlformatter-editorconfig-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string File(params string[] segments)
        {
            var path = segments.Aggregate(Root, Path.Combine);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }

        public void Write(params string[] segmentsAndContent)
        {
            var path = File(segmentsAndContent.Take(segmentsAndContent.Length - 1).ToArray());
            System.IO.File.WriteAllText(path, segmentsAndContent[segmentsAndContent.Length - 1]);
        }

        public void Dispose()
        {
            var root = Path.GetFullPath(Root);
            var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!root.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Temporary tree escaped the temp directory.");
            Directory.Delete(root, recursive: true);
        }
    }
}
