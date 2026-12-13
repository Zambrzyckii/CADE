using Cade.Domain.Tasks;

namespace Cade.Application.Verification;

public sealed record PendingScenario(TaskId Task, string Scenario)
{
    public override string ToString() => $"{Task.Value} {Scenario}";
}
