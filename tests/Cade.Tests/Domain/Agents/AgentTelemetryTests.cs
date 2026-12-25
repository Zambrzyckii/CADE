using Cade.Domain.Agents;

namespace Cade.Tests.Domain.Agents;

public sealed class AgentTelemetryTests
{
    [Theory]
    [InlineData(Termination.Exited, 0L, false, true)]
    [InlineData(Termination.Exited, 1L, false, false)]
    [InlineData(Termination.Exited, 0L, true, false)]
    [InlineData(Termination.TimedOut, null, false, false)]
    public void Finished_cleanly_needs_exit_0_and_a_result_without_error(
        Termination termination, long? exit, bool isError, bool clean)
    {
        var finished = new SessionFinished("s1", "success", isError, 3, 0.1m, 1000, null);

        var telemetry = new AgentTelemetry(null, finished, 0, exit, termination);

        Assert.Equal(clean, telemetry.FinishedCleanly);
    }

    [Fact]
    public void Missing_result_is_not_clean()
    {
        var telemetry = new AgentTelemetry(null, null, 0, 0, Termination.Exited);

        Assert.False(telemetry.FinishedCleanly);
    }
}
