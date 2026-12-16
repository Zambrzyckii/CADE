using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Worker.CommandLine;

namespace Cade.Worker.Commands;

internal sealed class EnqueueCommand(IHarness harness, ISchemaMigrator migrator, ITaskQueue queue, CommandOutput output)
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

        harness.ReadProjectInstructions(repository);
        harness.ReadVerification(repository);
        harness.ReadSidecars(repository);
        harness.ReadPolicy(repository);
        foreach (var kind in Enum.GetValues<RunKind>())
        {
            harness.ReadPromptTemplate(kind);
        }

        harness.ReadContinuationTemplate();

        harness.ReadReviewSkill(repository);

        await migrator.MigrateAsync(ct);
        var result = await queue.EnqueueAsync(
            new NewTask(TaskSource.File, spec.Id.Value, spec, repository, baseBranch, arguments.Priority), ct);

        var status = result.Created ? TaskStateNames.Name(TaskState.Queued) : $"already exists, {result.State.Name}";
        output.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"task {spec.Id} ({result.TaskId}): {status}"));
        return ExitCode.Success;
    }
}
