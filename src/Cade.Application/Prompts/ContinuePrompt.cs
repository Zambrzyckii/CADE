namespace Cade.Application.Prompts;

public sealed record ContinuePrompt(TaskPrompt Prompt, string Request) : IPromptValues
{
    public const string RequestPlaceholder = "request";
    public const string QuestionPlaceholder = "question";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>(Prompt.Values)
    {
        [RequestPlaceholder] = Request,
        [QuestionPlaceholder] = QuestionOffer.Paragraph
    };
}
