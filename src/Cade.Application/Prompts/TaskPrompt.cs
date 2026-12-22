using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Prompts;

public sealed record TaskPrompt(
    RepositoryId Repository, AgentBranch Branch, ProjectInstructions Instructions, VerificationRules Rules, TaskSpec Spec)
    : IPromptValues
{
    public const string RepositoryPlaceholder = "repo";
    public const string BranchPlaceholder = "branch";
    public const string InstructionsPlaceholder = "project_instructions";
    public const string TaskPlaceholder = "task";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [RepositoryPlaceholder] = Repository.ToString(),
        [BranchPlaceholder] = Branch.Value,
        [InstructionsPlaceholder] = Instructions.Text,
        [SizeLimitText.Placeholder] = SizeLimitText.For(Rules),
        [TaskPlaceholder] = Spec.Body
    };
}
