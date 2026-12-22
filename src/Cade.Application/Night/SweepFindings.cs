using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Night;

public static class SweepFindings
{
    // The sweep runs in a sandbox that holds the Claude token and its lines are agent influenced, so every free text is
    // redacted before it can be stored. A category is a slug.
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
