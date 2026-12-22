using Cade.Application.Ports;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Night;

public sealed class FindingFiling(IFindingStore findings)
{
    // Stores the verdicts of the triage and has the outbox open one issue for each finding to file. judged are the findings
    // that the triage was given. Returns the number of filed findings.
    public Task<int> FileAsync(
        JobKey job, RunId triageRun, RepositoryId repository, TriageAnswer.Accepted answer,
        IReadOnlyList<FindingSummary> judged, CancellationToken ct)
    {
        var byKey = judged.ToDictionary(finding => finding.Key);
        return findings.ApplyTriageAsync(
            job, triageRun, [.. answer.Items.Select(item => Triaged(item, repository, byKey))], ct);
    }

    private static TriagedFinding Triaged(
        FindingVerdictItem item, RepositoryId repository, Dictionary<FindingKey, FindingSummary> judged)
    {
        if (item is not FindingVerdictItem.File file)
        {
            return new TriagedFinding.NotFiled(item);
        }

        var finding = judged[file.Finding];
        return new TriagedFinding.Filed(
            file, FindingIssues.ActionFor(repository, finding, FindingIssues.BodyFor(file.Issue, finding)));
    }
}
