using Cade.Domain.Jobs;

namespace Cade.Application.Night;

public abstract record NightRunResult
{
    public sealed record Ended(JobProgress Progress, int FindingsWaiting) : NightRunResult;

    public record Failed(string Reason) : NightRunResult;

    // The run has no row in runs, so its findings could not be stored. The record of a next run would most likely be lost too,
    // so none follows for the job.
    public sealed record Unrecorded(string Reason) : Failed(Reason);
}
