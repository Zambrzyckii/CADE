using Cade.Application.Ports;
using Cade.Domain.Tasks;
using Cade.Worker.CommandLine;

namespace Cade.Worker.Commands;

internal sealed class RetryCommand(ISchemaMigrator migrator, ITaskQueue queue, CommandOutput output)
{
    public async Task<ExitCode> RunAsync(RetryArguments arguments, CancellationToken ct)
    {
        var task = TaskId.Parse(arguments.Task);

        await migrator.MigrateAsync(ct);
        var result = await queue.RetryAsync(task, ct);
        if (result.Requeued)
        {
            output.Out.WriteLine($"task {task}: queued again");
            return ExitCode.Success;
        }

        output.Error.WriteLine(
            result.State is { } state
                ? $"task {task} is {state.Name}, only {TaskState.NeedsHuman.Name} can be retried"
                : $"no task {task}");
        return ExitCode.Refused;
    }
}
