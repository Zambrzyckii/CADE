using System.Globalization;
using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Worker.CommandLine;

namespace Cade.Worker.Commands;

internal sealed class EnqueueCommand(
    HarnessPreflight preflight, ISchemaMigrator migrator, ITaskQueue queue, CommandOutput output)
{
    public async Task<ExitCode> RunAsync(EnqueueArguments arguments, CancellationToken ct)
    {
        var spec = TaskFile.Read(arguments.TaskPath);
        var repository = RepositoryId.Parse(arguments.Repository);
        var baseBranch = BranchName.Parse(arguments.BaseBranch);
        if (IssueTaskIds.ReservedMessage(spec.Id) is { } reserved)
        {
            throw new InvalidInputException(reserved);
        }

        preflight.Check(repository);

        await migrator.MigrateAsync(ct);
        var result = await queue.EnqueueAsync(
            new NewTask(
                Source: TaskSource.File,
                ExternalId: spec.Id.Value,
                Spec: spec,
                Repository: repository,
                BaseBranch: baseBranch,
                Priority: arguments.Priority),
            ct);

        var status = result.Created ? TaskStateNames.Name(TaskState.Queued) : $"already exists, {result.State.Name}";
        output.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"task {spec.Id} ({result.Key}): {status}"));
        return ExitCode.Success;
    }
}
