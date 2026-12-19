using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Domain.Repositories;

namespace Cade.Application.Intake;

public static class HarnessPreflight
{
    // Reads every harness file and prompt template that a run of a task of the repository may read. Each read validates
    // its file and throws on the first problem, so the order of the reads decides which problem a harness with several
    // broken files reports.
    public static void Check(IHarness harness, RepositoryId repository)
    {
        harness.ReadProjectInstructions(repository);
        harness.ReadVerification(repository);
        harness.ReadSidecars(repository);
        harness.ReadPolicy(repository);
        foreach (var kind in Enum.GetValues<PromptKind>())
        {
            harness.ReadPromptTemplate(kind);
        }

        harness.ReadReviewSkill(repository);
    }
}
