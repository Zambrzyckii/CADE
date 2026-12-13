using Cade.Application.Runs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Worker.CommandLine;

internal sealed class RunOnceCommand(RunService runs, CommandOutput output)
{
    public async Task<ExitCode> RunAsync(RunOnceArguments arguments, CancellationToken ct)
    {
        var task = TaskFile.Read(arguments.TaskPath);
        var repository = RepositoryId.Parse(arguments.Repository);
        var baseBranch = BranchName.Parse(arguments.BaseBranch);

        var report = await runs.RunAsync(new RunRequest(RunKind.Implement, task, repository, baseBranch), ct);

        output.Out.WriteLine($"outcome: {report.Outcome}");
        if (report.RecordLocation is null)
        {
            output.Out.WriteLine("record: not saved");
            return ExitCode.Error;
        }

        output.Out.WriteLine($"record: {report.RecordLocation}");
        return report.Outcome.IsSuccess ? ExitCode.Success : ExitCode.RunFailed;
    }
}
