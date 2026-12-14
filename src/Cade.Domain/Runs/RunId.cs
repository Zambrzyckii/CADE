using System.Globalization;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs;

public sealed record RunId
{
    private RunId(string value) => Value = value;

    public string Value { get; }

    public static RunId Parse(string value) =>
        TaskId.TryParse(value, out _)
            ? new RunId(value)
            : throw new InvalidInputException($"Run id '{value}' must be lowercase words joined by '-'.");

    public static RunId For(TaskId task, DateTimeOffset startedAt) =>
        new($"{task.Value}-{startedAt.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}");

    public static RunId For(TaskId task, DateTimeOffset startedAt, RunKind kind, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        var implement = For(task, startedAt);
        var number = sequence.ToString(CultureInfo.InvariantCulture);
        return kind switch
        {
            RunKind.Implement when sequence == 1 => implement,
            RunKind.Implement => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "An implement run has sequence 1."),
            RunKind.Review => new($"{implement.Value}-review-{number}"),
            RunKind.Fix => new($"{implement.Value}-fix-{number}"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
        };
    }

    public static RunId ForVerifier(TaskId task, DateTimeOffset startedAt, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        return new($"{For(task, startedAt).Value}-verify-{sequence.ToString(CultureInfo.InvariantCulture)}");
    }

    public override string ToString() => Value;
}
