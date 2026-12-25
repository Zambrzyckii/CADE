using System.Globalization;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Night;

/// <summary>
/// The run pipeline names a run, its branch and its log scope after a TaskSpec, and a run of a job has no task.
/// So CADE writes the spec, and TaskSpec.Parse checks it against the rules of every other spec.
/// </summary>
public static class JobSpecs
{
    public static TaskSpec For(ProjectName project, RunKind kind, DateOnly night)
    {
        if (!kind.IsOwnedByJob)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only a sweep or a triage is a run of a job.");
        }

        var name = RunKindNames.Name(kind);
        var date = night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var id = TaskId.Parse($"{project}-{name}-{night.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}");
        return TaskSpec.Parse(
            id: id,
            markdown: $"""
                # Night {name} of {date}

                ## Goal
                Read the repository for CADE's night of {date}. This spec names a job of CADE and not a task of the owner.

                ## Acceptance criteria
                - The run finished and CADE read its output

                ## Kind
                {TaskKindNames.Name(TaskKind.Chore)}

                """,
            source: $"The spec of the job run '{id}'");
    }
}
