using Cade.Application.Agents;
using Cade.Domain.Agents;

namespace Cade.Tests.Application;

public sealed class AgentEventAccumulatorTests
{
    [Fact]
    public void First_session_wins_last_result_wins_and_tools_are_counted()
    {
        var firstSession = new SessionStarted("s1", "model-a", "2.1.340");
        var firstResult = new SessionFinished("s1", "error_max_turns", true, 3, 0.1m, 100, null);
        var lastResult = new SessionFinished("s1", "success", false, 5, 0.2m, 200, null);
        var accumulator = new AgentEventAccumulator();

        accumulator.AddRange([firstSession, new ToolCalled("Bash"), firstResult]);
        accumulator.AddRange([new SessionStarted("s2", "model-b", null), new ToolCalled("Edit"), lastResult]);
        var telemetry = accumulator.ToTelemetry(0, Termination.Exited);

        Assert.Same(firstSession, telemetry.Session);
        Assert.Same(lastResult, telemetry.Finished);
        Assert.Equal(2, telemetry.ToolCalls);
        Assert.Equal(0, telemetry.ExitCode);
        Assert.Equal(Termination.Exited, telemetry.Termination);
    }
}
