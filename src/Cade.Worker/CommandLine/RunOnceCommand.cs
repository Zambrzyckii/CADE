using Cade.Application.Runs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Worker.CommandLine;

internal sealed class RunOnceCommand(RunService runs, CommandOutput output)
{
    public async Task<ExitCode> RunAsync(RunOnceArguments arguments, CancellationToken ct)
    {
        var task = TaskFile.Read(arguments.TaskPath);
        var repository = RepositoryId.Parse(arguments.Repository);
        var baseBranch = BranchName.Parse(arguments.BaseBranch);

        var report = await runs.RunAsync(new RunRequest(RunKind.Implement, task, repository, baseBranch), ct);

        if (report.RetainedWorkspace is { GitMetadata: GitMetadataState.StillPresent } kept)
        {
            output.Error.WriteLine(
                $"warning: the kept workspace '{kept.Location.Value}' still has a .git entry. Never run git or open a git-aware tool there.");
        }

        output.Out.WriteLine($"outcome: {report.Outcome}");
        if (report.PullRequest is not null)
        {
            output.Out.WriteLine($"pull request: {report.PullRequest}");
        }

        output.Out.WriteLine($"record: {report.RecordLocation}");
        return report.Outcome.IsSuccess ? ExitCode.Success : ExitCode.RunFailed;
    }
}
