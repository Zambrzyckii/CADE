using System.Globalization;
using Cade.Application.Prompts;
using Cade.Domain.Repositories;

namespace Cade.Application.Runs.Kinds.Sweep;

public sealed record SweepPrompt(RepositoryId Repository, ProjectInstructions Instructions, string SweepSkill, DateOnly Night)
    : IPromptValues
{
    public const string SweepSkillPlaceholder = "sweep_skill";
    public const string NightPlaceholder = "night";
    public const string WeekdayPlaceholder = "weekday";

    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        [TaskPrompt.RepositoryPlaceholder] = Repository.ToString(),
        [TaskPrompt.InstructionsPlaceholder] = Instructions.Text,
        [SweepSkillPlaceholder] = SweepSkill,
        [NightPlaceholder] = Night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [WeekdayPlaceholder] = Night.DayOfWeek.ToString(),
    };
}
