using Cade.Application.Ports;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Worker.CommandLine;

namespace Cade.Worker.Commands;

internal sealed class RetryCommand(ISchemaMigrator migrator, ITaskQueue queue, CommandOutput output)
{
    public async Task<ExitCode> RunAsync(RetryArguments arguments, CancellationToken ct)
    {
        var task = TaskId.Parse(arguments.Task);

        await migrator.MigrateAsync(ct);
        var result = await queue.RetryAsync(task, ct);
        switch (result)
        {
            case TransitionResult.Applied:
                output.Out.WriteLine($"task {task}: queued again");
                return ExitCode.Success;
            case TransitionResult.NotApplicable notApplicable:
                output.Error.WriteLine(
                    $"task {task} is {notApplicable.Current.Name}, only {TaskState.NeedsHuman.Name} can be retried");
                return ExitCode.Refused;
            case TransitionResult.Missing:
                output.Error.WriteLine($"no task {task}");
                return ExitCode.Refused;
            default:
                throw new InvalidOperationException($"Unknown transition result {result.GetType().Name}.");
        }
    }
}
