using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Runs.Kinds;
using Cade.Domain.Repositories;

namespace Cade.Application.Intake;

public sealed class HarnessPreflight(IHarness harness, IEnumerable<RunKindDefinition> kinds)
{
    public void Check(RepositoryId repository)
    {
        harness.ReadProjectInstructions(repository);
        harness.ReadVerification(repository);
        harness.ReadSidecars(repository);
        harness.ReadPolicy(repository);
        foreach (var kind in Enum.GetValues<PromptKind>())
        {
            harness.ReadPromptTemplate(kind);
        }

        foreach (var definition in kinds)
        {
            switch (definition.Shape.Skill)
            {
                case SkillNeed.Required:
                    harness.ReadSkill(repository, definition.Kind);
                    break;
                case SkillNeed.Optional:
                    harness.FindSkill(repository, definition.Kind);
                    break;
            }
        }
    }
}
