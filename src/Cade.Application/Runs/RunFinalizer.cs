using Cade.Application.Ports;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunFinalizer(
    IWorkspaceStore workspaces, IRunRecordStore records, ProvenanceFactory provenance, ILogger<RunFinalizer> logger)
{
    public async Task<RunReport> FinishAsync(RunContext context, TimeSpan duration)
    {
        var run = context.Run;
        var outcome = run.Outcome ?? throw new InvalidOperationException("A run cannot be finalized before it has an outcome.");
        var retained = Settle(run, outcome);

        var secrets = context.Prepared.Secrets;
        var record = new RunRecord(
            run.Identity,
            provenance.For(context.Prepared, run.Agent),
            run.Agent,
            new RunResult(outcome, run.PullRequest, [.. run.Errors.Select(secrets.Redact)], run.StartedAt, duration));

        // A cancelled run must still leave its record.
        var location = await records.SaveAsync(record, CancellationToken.None);
        return new RunReport(outcome, run.PullRequest, location, retained);
    }

    private RetainedWorkspace? Settle(Run run, RunOutcome outcome)
    {
        if (run.Workspace is not { } workspace)
        {
            return null;
        }

        RetainedWorkspace? retained = null;
        if (outcome.KeepsWorkspace || !TryDiscard(run, workspace))
        {
            retained = workspaces.Retain(workspace);
            Log.WorkspaceRetained(logger, retained.Workspace.Value, retained.Archive);
            if (retained.Failure is { } failure)
            {
                run.AddError($"could not archive the workspace: {failure}");
            }
        }

        TryRelease(run, workspace);
        return retained;
    }

    private bool TryDiscard(Run run, Workspace workspace)
    {
        try
        {
            workspaces.Discard(workspace);
            return true;
        }
        catch (Exception exception)
        {
            run.AddError($"could not delete the workspace: {exception.Message}");
            return false;
        }
    }

    private void TryRelease(Run run, Workspace workspace)
    {
        try
        {
            workspaces.Release(workspace);
        }
        catch (Exception exception)
        {
            run.AddError($"could not delete the git directory: {exception.Message}");
        }
    }
}
