using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Domain.Repositories;

public sealed record AgentBranch
{
    public const string Prefix = "agent/";

    private AgentBranch(string value) => Value = value;

    public string Value { get; }

    public static AgentBranch For(TaskId task) => new(Prefix + task.Value);

    public static AgentBranch Parse(string value)
    {
        var rule = RuleBrokenBy(value);
        return rule is null
            ? new AgentBranch(value)
            : throw new InvalidInputException($"Branch '{value}' is invalid, {rule}.");
    }

    public override string ToString() => Value;

    private static string? RuleBrokenBy(string value)
    {
        if (!value.StartsWith(Prefix, StringComparison.Ordinal) || value.Length == Prefix.Length)
        {
            return $"it is not under '{Prefix}'";
        }

        if (!TaskId.TryParse(value[Prefix.Length..], out _, out _))
        {
            return $"it is not '{Prefix}' followed by a task id";
        }

        return null;
    }
}
