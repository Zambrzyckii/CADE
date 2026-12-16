namespace Cade.Application.Delivery;

// A note shows its result inside a code span unless it was built through Trusted, so a note that holds agent or check
// text cannot reach the pull request raw by default. The flag, the factory and the setter of Result are internal, so
// code outside this assembly can neither set the flag nor carry it to new text with a with expression.
public sealed record StageNote
{
    public StageNote(string stage, string result)
    {
        Stage = stage;
        Result = result;
    }

    public string Stage { get; init; }

    public string Result { get; internal init; }

    internal bool IsCadeText { get; init; }

    internal static StageNote Trusted(string stage, string result) => new(stage, result) { IsCadeText = true };
}
