namespace Cade.Application.Delivery.PullRequests;

/// <summary>
/// Result is shown inside a code span unless the note came from <see cref="Trusted"/>.
/// <see cref="IsCadeText"/>, the factory and the setter of Result are internal, so outside code cannot put the flag on new text.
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
