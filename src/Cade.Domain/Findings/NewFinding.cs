using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Domain.Findings;

// The case says who reported the finding, and with it whether a task or a job owns it.
public abstract record NewFinding(RunId Run, RepositoryId Repository, string Text, string? Path)
{
    public sealed record FromReviewer(RunId Run, TaskKey Task, RepositoryId Repository, string Text, string? Path)
        : NewFinding(Run, Repository, Text, Path);

    public sealed record FromSweep(
        RunId Run, JobKey Job, RepositoryId Repository, string Text, string? Path, string? Evidence, string? Category)
        : NewFinding(Run, Repository, Text, Path);
}
