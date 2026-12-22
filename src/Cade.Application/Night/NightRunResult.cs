using Cade.Domain.Jobs;

namespace Cade.Application.Night;

// FindingsWaiting is the number of findings that wait for a verdict after the run, or null when the run did not change it or it
// could not be read.
public abstract record NightRunResult
{
    public sealed record Ended(JobProgress Progress, int? FindingsWaiting) : NightRunResult;

    public record Failed(string Reason, int? FindingsWaiting = null) : NightRunResult;

    // The run has no row in runs, so its findings could not be stored. The record of a next run would most likely be lost too,
    // so none follows for the job.
    public sealed record Unrecorded(string Reason) : Failed(Reason);
}
