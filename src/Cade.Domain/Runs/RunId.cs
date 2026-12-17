using System.Globalization;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs;

public sealed record RunId
{
    private const string Rule =
        "it must be <task id>-<yyyyMMddHHmmss>, optionally followed by -review-<n>, -fix-<n> or -verify-<n> " +
        "with n at least 1 and without a leading zero";

    private const int StampLength = 14;

    private static readonly string[] SequenceKinds = ["review", "fix", "verify"];

    private RunId(string value) => Value = value;

    public string Value { get; }

    public static RunId Parse(string value) =>
        Follows(value)
            ? new RunId(value)
            : throw new InvalidInputException($"Run id '{value}' is invalid, {Rule}.");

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

    // Accepts exactly the ids that For and ForVerifier build, an implement run id alone or followed by a kind and a
    // sequence. The task id inside may itself hold words such as review or fix.
    private static bool Follows(string value)
    {
        if (IsImplementRun(value))
        {
            return true;
        }

        var dash = value.LastIndexOf('-');
        if (dash < 0 || !IsSequence(value[(dash + 1)..]))
        {
            return false;
        }

        var head = value[..dash];
        return SequenceKinds.Any(kind =>
            head.EndsWith($"-{kind}", StringComparison.Ordinal) && IsImplementRun(head[..^(kind.Length + 1)]));
    }

    private static bool IsImplementRun(string value) =>
        value.Length > StampLength + 1
        && value[^(StampLength + 1)] == '-'
        && value[^StampLength..].All(char.IsAsciiDigit)
        && TaskId.TryParse(value[..^(StampLength + 1)], out _);

    private static bool IsSequence(string text) =>
        text is [not '0', ..] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
