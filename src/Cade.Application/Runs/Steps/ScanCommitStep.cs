using Cade.Application.Delivery;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class ScanCommitStep(IWorkspaceGit git) : IRunStep
{
    public Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var commit = context.Run.Commit ?? throw new InvalidOperationException("The run has no commit to scan.");
        var found = git.FindSecret(context.Workspace, commit, SecretScanPolicy.NeedlesFor(context.Prepared.Secrets));
        return Task.FromResult(
            found is { } needle
                ? StepResult.Finish(RunOutcome.SecretDetected, $"secret found in commit: {needle.Label}")
                : StepResult.Continue);
    }
}
