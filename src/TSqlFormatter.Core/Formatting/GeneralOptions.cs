using TSqlFormatter.Core.Layout;

namespace TSqlFormatter.Core.Formatting;

public sealed class GeneralOptions
{
    public GeneralOptions(
        int maxLineWidth = 100,
        DocLineEnding lineEnding = DocLineEnding.Lf,
        bool finalNewline = false,
        bool trimTrailingWhitespace = false)
    {
        if (maxLineWidth < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLineWidth));
        }

        if (!Enum.IsDefined(typeof(DocLineEnding), lineEnding))
        {
            throw new ArgumentOutOfRangeException(nameof(lineEnding));
        }

        MaxLineWidth = maxLineWidth;
        LineEnding = lineEnding;
        FinalNewline = finalNewline;
        TrimTrailingWhitespace = trimTrailingWhitespace;
    }

    public int MaxLineWidth { get; }

    public DocLineEnding LineEnding { get; }

    internal string Newline => LineEnding switch
    {
        DocLineEnding.CrLf => "\r\n",
        DocLineEnding.Cr => "\r",
        _ => "\n"
    };

    public bool FinalNewline { get; }

    /// <summary>Remove horizontal whitespace at line ends outside SQL tokens.</summary>
    public bool TrimTrailingWhitespace { get; }
}
