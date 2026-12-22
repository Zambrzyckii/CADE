using Cade.Application.Prompts;
using Cade.Application.Verification;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Plan;

public sealed record PlanPrompt(
    RepositoryId Repository, ProjectInstructions Instructions, string PlanSkill, VerificationRules Rules, TaskSpec Spec,
    string? Feedback)
    : IPromptValues
{
    public const string PlanSkillPlaceholder = "plan_skill";
    public const string FeedbackPlaceholder = "feedback";
    public const string NoFeedback = "No earlier split of this epic was refused.";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [TaskPrompt.RepositoryPlaceholder] = Repository.ToString(),
        [TaskPrompt.InstructionsPlaceholder] = Instructions.Text,
        [PlanSkillPlaceholder] = PlanSkill,
        [SizeLimitText.Placeholder] = SizeLimitText.For(Rules),
        [TaskPrompt.TaskPlaceholder] = Spec.Body,
        [FeedbackPlaceholder] = Feedback ?? NoFeedback,
    };
}
