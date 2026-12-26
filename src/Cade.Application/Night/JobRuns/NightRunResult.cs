using Cade.Domain.Jobs;

namespace Cade.Application.Night.JobRuns;

/// <summary>FindingsWaiting is null when the run did not change the number or the number could not be read.</summary>
public abstract record NightRunResult
{
    public sealed record Ended(JobProgress Progress, int? FindingsWaiting) : NightRunResult;

    public record Failed(string Reason, int? FindingsWaiting = null) : NightRunResult;

    /// <summary>
    /// The run is not recorded, so its findings could not be stored.
    /// No run follows for the job, because its record would most likely be lost too.
    /// </summary>
    public sealed record Unrecorded(string Reason) : Failed(Reason);
}
