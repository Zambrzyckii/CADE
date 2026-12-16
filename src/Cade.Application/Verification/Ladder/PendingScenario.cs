using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

public sealed record PendingScenario(TaskId Task, string Scenario)
{
    public override string ToString() => $"{Task.Value} {Scenario}";
}
