using Cade.Domain.Tasks;

namespace Cade.Application.Prompts;

public sealed record ReviewPrompt(TaskSpec Spec, string ReviewSkill, string Diff, string? Handoff) : IPromptValues
{
    public const string ReviewSkillPlaceholder = "review_skill";
    public const string DiffPlaceholder = "diff";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [TaskPrompt.TaskPlaceholder] = Spec.Body,
        [ReviewSkillPlaceholder] = ReviewSkill,
        [DiffPlaceholder] = Diff,
        [FixPrompt.HandoffPlaceholder] = Handoff ?? FixPrompt.NoHandoff
    };
}
