namespace Cade.Application.Prompts;

public interface IPromptValues
{
    IReadOnlyDictionary<string, string> Values { get; }
}
