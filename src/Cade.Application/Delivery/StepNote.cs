namespace Cade.Application.Delivery;

// A note shows its result inside a code span unless it was built through Trusted, so a note that holds agent or check
// text cannot reach the pull request raw by default. The flag, the factory and the setter of Result are internal, so
// code outside this assembly can neither set the flag nor carry it to new text with a with expression.
public sealed record StepNote
{
    public StepNote(string step, string result)
    {
        Step = step;
        Result = result;
    }

    public string Step { get; init; }

    public string Result { get; internal init; }

    internal bool IsCadeText { get; init; }

    internal static StepNote Trusted(string step, string result) => new(step, result) { IsCadeText = true };
}
