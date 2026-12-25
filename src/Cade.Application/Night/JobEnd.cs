using Cade.Domain.Jobs;

namespace Cade.Application.Night;

internal sealed record JobEnd(JobOutcome Outcome, string? Reason);
