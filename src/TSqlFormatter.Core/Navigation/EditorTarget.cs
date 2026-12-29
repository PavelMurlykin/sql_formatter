namespace TSqlFormatter.Core.Navigation;

/// <summary>Capture the original document version and stream selection across asynchronous editor work.</summary>
public sealed class EditorTarget
{
    private readonly object snapshot;
    private readonly int caret;
    private readonly int start;
    private readonly int length;

    public EditorTarget(object snapshot, int caret, int start, int length)
    {
        this.snapshot = snapshot;
        this.caret = caret;
        this.start = start;
        this.length = length;
    }

    public bool Matches(object version, int position, int selectionStart, int selectionLength) =>
        ReferenceEquals(snapshot, version) && caret == position && start == selectionStart && length == selectionLength;
}
