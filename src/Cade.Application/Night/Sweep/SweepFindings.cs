using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Night.Sweep;

public static class SweepFindings
{
    /// <summary>
    /// Every free text is redacted before it can be stored, because the sweep runs in a sandbox that holds the Claude token.
    /// A category is a slug and stays as it is.
    /// </summary>
    public static IReadOnlyList<NewFinding> For(
        IReadOnlyList<FindingLine> lines, RunId run, JobKey job, RepositoryId repository, Func<string, string> redact) =>
        [.. lines.Select(line => new NewFinding.FromSweep(
            Run: run,
            Job: job,
            Repository: repository,
            Text: redact(line.Text),
            Path: line.Path is null ? null : redact(line.Path),
            Evidence: line.Evidence is null ? null : redact(line.Evidence),
            Category: line.Category))];
}
