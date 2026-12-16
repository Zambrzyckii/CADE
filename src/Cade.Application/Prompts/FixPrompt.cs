namespace Cade.Application.Prompts;

public sealed record FixPrompt(TaskPrompt Prompt, string Failure, string? Handoff) : IPromptValues
{
    public const string FailurePlaceholder = "failure";
    public const string HandoffPlaceholder = "handoff";
    public const string NoHandoff = "The earlier run wrote no handoff.";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>(Prompt.Values)
    {
        [FailurePlaceholder] = Failure,
        [HandoffPlaceholder] = Handoff ?? NoHandoff
    };
}
