using Cade.Domain.Errors;
using Cade.Domain.Tasks.SpecReading;

namespace Cade.Domain.Tasks;

public sealed record TaskSpec(
    TaskId Id, TaskTitle Title, string Body, TaskKind Kind, TaskId? Parent, IReadOnlyList<TaskId> DependsOn)
{
    public const string NoResponse = "_No response_";

    public static IReadOnlyList<string> Problems(TaskId id, string markdown) =>
        TaskSpecReader.Read(id, markdown) is InvalidReading invalid ? invalid.Problems : [];

    public static TaskSpec Parse(TaskId id, string markdown, string source) => TaskSpecReader.Read(id, markdown) switch
    {
        ValidReading valid => new TaskSpec(
            Id: id,
            Title: valid.Title,
            Body: markdown,
            Kind: valid.Kind,
            Parent: valid.Parent,
            DependsOn: valid.DependsOn),
        InvalidReading invalid => throw new InvalidInputException($"{source} is invalid, {invalid.Problems[0]}."),
        var other => throw new InvalidOperationException($"Unknown task spec reading {other.GetType().Name}."),
    };
}
