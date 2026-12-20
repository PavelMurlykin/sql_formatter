using TSqlFormatter.Core.Formatting;

namespace TSqlFormatter.Configuration;

/// <summary>The options produced by a valid JSON configuration, or its diagnostics.</summary>
public sealed class ConfigurationParseResult
{
    internal ConfigurationParseResult(FormattingOptions? options, IReadOnlyList<FormatterDiagnostic> diagnostics, bool? utf8Bom = null)
    {
        Options = options;
        Diagnostics = diagnostics;
        Utf8Bom = utf8Bom;
    }

    public FormattingOptions? Options { get; }

    public IReadOnlyList<FormatterDiagnostic> Diagnostics { get; }

    /// <summary>File-only UTF-8 preamble policy. Null preserves the existing encoding.</summary>
    public bool? Utf8Bom { get; }

    public bool Succeeded => Options is not null;
}
