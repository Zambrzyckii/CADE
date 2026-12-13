using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class OpenPullRequestStep(PullRequestPublisher publisher, ProvenanceFactory provenance) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var (run, secrets) = (context.Run, context.Prepared.Secrets);
        var body = PullRequestBody.Build(run.Task, run.Identity, provenance.For(context.Prepared, run.Agent), context.Agent);
        var draft = new PullRequestDraft(run.Repository, run.Branch, run.BaseBranch, run.Task.Title, body);

        var pullRequest = await publisher.PublishAsync(draft, secrets, ct);
        run.RecordPullRequest(pullRequest.Url);
        return StepResult.Finish(RunOutcome.PullRequestOpened);
    }
}
