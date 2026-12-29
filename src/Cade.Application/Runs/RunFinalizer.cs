using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Workspaces;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunFinalizer(
    IWorkspaceStore workspaces, IRunRecordStore records, ProvenanceFactory provenance, ILogger<RunFinalizer> logger)
{
    /// <summary>
    /// The record is saved with CancellationToken.None, because a cancelled run must still leave its record.
    /// A failed save is caught and reported in <see cref="RunReport.Save"/>, because it must not hide the run from the pipeline.
    /// </summary>
    public async Task<RunReport> FinishAsync(RunContext context, TimeSpan duration)
    {
        var run = context.Run;
        var outcome = run.Outcome ?? throw new InvalidOperationException("A run cannot be finalized before it has an outcome.");
        var archiveResult = Settle(run, outcome);

        var secrets = context.Prepared.Secrets;
        var record = new RunRecord(
            run.Identity,
            provenance.For(context.Prepared, run.Telemetry, context.Profile.Model),
            run.Telemetry,
            new RunResult(outcome, [.. run.Errors.Select(secrets.Redact)], run.StartedAt, duration, run.Document));

        SaveResult save;
        try
        {
            save = new SaveResult.Saved(await records.SaveAsync(record, CancellationToken.None));
        }
        catch (Exception exception)
        {
            Log.RunRecordNotSaved(logger, secrets.Redact(exception.ToString()));
            var error = $"could not save the run record: {secrets.Redact(exception.Message)}";
            record = record with { Result = record.Result with { Errors = [.. record.Result.Errors, error] } };
            save = new SaveResult.NotSaved(error);
        }

        return new RunReport(
            Outcome: outcome,
            Record: record,
            Save: save,
            Workspace: run.Workspace,
            Commit: run.Commit,
            ArchiveResult: archiveResult);
    }

    private ArchiveResult? Settle(Run run, RunOutcome outcome)
    {
        if (run.Workspace is not { } workspace)
        {
            return null;
        }

        ArchiveResult? archiveResult = null;
        if (outcome.ArchivesWorkspace || !TryDiscard(run, workspace))
        {
            archiveResult = workspaces.Archive(workspace);
            Log.WorkspaceArchived(
                logger: logger,
                location: archiveResult.Workspace.Value,
                archive: (archiveResult as ArchiveResult.Archived)?.Archive);
            if (archiveResult is ArchiveResult.NotArchived notArchived)
            {
                run.AddError($"could not archive the workspace: {notArchived.Failure}");
            }
        }

        if (!outcome.KeepsGitDirectory)
        {
            TryRelease(run, workspace);
        }

        return archiveResult;
    }

    private bool TryDiscard(Run run, Workspace workspace)
    {
        if (WorkspaceCleanup.TryDeleteWorkspace(workspaces, workspace) is { } failure)
        {
            run.AddError($"could not delete the workspace: {failure}");
            return false;
        }

        return true;
    }

    private void TryRelease(Run run, Workspace workspace)
    {
        if (WorkspaceCleanup.TryDeleteGitDirectory(workspaces, workspace) is { } failure)
        {
            run.AddError($"could not delete the git directory: {failure}");
        }
    }
}
