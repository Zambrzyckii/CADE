namespace Cade.Application.Delivery;

// A note shows its result inside a code span unless it was built through Trusted, so a note that holds agent or check
// text cannot reach the pull request raw by default. Only code in this assembly can set the flag.
public sealed record StepNote(string Step, string Result)
{
    internal bool IsCadeText { get; init; }

    public static StepNote Trusted(string step, string result) => new(step, result) { IsCadeText = true };
}
