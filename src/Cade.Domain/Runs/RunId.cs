using System.Globalization;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs;

public sealed record RunId
{
    private const string Rule =
        "it must be <task id>-<yyyyMMddHHmmss>, optionally followed by -review-<n>, -fix-<n>, -verify-<n>, -plan-<n>, " +
        "-sweep-<n> or -triage-<n> with n at least 1 and without a leading zero";

    private const int StampLength = 14;

    private static readonly string[] SequenceKinds = ["review", "fix", "verify", "plan", "sweep", "triage"];

    private RunId(string value) => Value = value;

    public string Value { get; }

    public static RunId Parse(string value) =>
        Follows(value)
            ? new RunId(value)
            : throw new InvalidInputException($"Run id '{value}' is invalid, {Rule}.");

    public static RunId For(TaskId task, DateTimeOffset startedAt) =>
        new($"{task.Value}-{startedAt.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}");

    public static RunId For(TaskId task, DateTimeOffset startedAt, RunRole role, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        var implement = For(task, startedAt);
        var number = sequence.ToString(CultureInfo.InvariantCulture);
        return role switch
        {
            RunRole.Implement when sequence == 1 => implement,
            RunRole.Implement =>
                throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "An implement run has sequence 1."),
            RunRole.Review => new($"{implement.Value}-review-{number}"),
            RunRole.Fix => new($"{implement.Value}-fix-{number}"),
            RunRole.Verifier => new($"{implement.Value}-verify-{number}"),
            RunRole.Plan => new($"{implement.Value}-plan-{number}"),
            RunRole.Sweep => new($"{implement.Value}-sweep-{number}"),
            RunRole.Triage => new($"{implement.Value}-triage-{number}"),
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown run role."),
        };
    }

    public override string ToString() => Value;

    /// <summary>
    /// Accepts exactly the ids that the For methods build, an implement run id alone or followed by a kind and a sequence.
    /// The kind is read from the end, because the task id inside may itself hold words such as review or fix.
    /// </summary>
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
        && TaskId.TryParse(value[..^(StampLength + 1)], out _, out _);

    private static bool IsSequence(string text) =>
        text is [not '0', ..] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
