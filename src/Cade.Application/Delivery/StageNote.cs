namespace Cade.Application.Delivery;

/// <summary>
/// Result is shown inside a code span unless the note came from <see cref="Trusted"/>.
/// So agent or check text cannot reach the pull request raw by default.
/// <see cref="IsCadeText"/>, the factory and the setter of Result are internal.
/// So code outside the assembly can neither set the flag nor carry it to a new text in a with expression.
/// </summary>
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
