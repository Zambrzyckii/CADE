namespace Cade.Application.Prompts;

public sealed record FixPrompt(TaskPrompt Prompt, string Failure, string? Handoff) : IPromptValues
{
    public const string FailurePlaceholder = "failure";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>(Prompt.Values)
    {
        [FailurePlaceholder] = Failure,
        [EarlierHandoff.Placeholder] = Handoff ?? EarlierHandoff.None
    };
}
