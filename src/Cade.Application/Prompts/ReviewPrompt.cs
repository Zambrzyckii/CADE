using Cade.Application.Verification;
using Cade.Domain.Tasks;

namespace Cade.Application.Prompts;

public sealed record ReviewPrompt(TaskSpec Spec, string ReviewSkill, VerificationRules Rules, string Diff, string? Handoff)
    : IPromptValues
{
    public const string ReviewSkillPlaceholder = "review_skill";
    public const string DiffPlaceholder = "diff";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [TaskPrompt.TaskPlaceholder] = Spec.Body,
        [ReviewSkillPlaceholder] = ReviewSkill,
        [SizeLimitText.Placeholder] = SizeLimitText.For(Rules),
        [DiffPlaceholder] = Diff,
        [EarlierHandoff.Placeholder] = Handoff ?? EarlierHandoff.None
    };
}
