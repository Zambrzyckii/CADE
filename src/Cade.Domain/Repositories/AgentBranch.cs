using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Domain.Repositories;

public sealed record AgentBranch
{
    public const string Prefix = "agent/";

    private AgentBranch(string value) => Value = value;

    public string Value { get; }

    public static AgentBranch For(TaskId task) => new(Prefix + task.Value);

    public static AgentBranch Parse(string value) =>
        value.StartsWith(Prefix, StringComparison.Ordinal) && value.Length > Prefix.Length
            ? new AgentBranch(value)
            : throw new InvalidInputException($"Branch '{value}' is not under '{Prefix}'.");

    public override string ToString() => Value;
}
