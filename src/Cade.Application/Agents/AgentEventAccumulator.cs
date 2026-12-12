using Cade.Domain.Agents;

namespace Cade.Application.Agents;

public sealed class AgentEventAccumulator
{
    private SessionStarted? _session;
    private SessionFinished? _finished;
    private int _toolCalls;

    public void AddRange(IEnumerable<AgentEvent> events)
    {
        foreach (var agentEvent in events)
        {
            switch (agentEvent)
            {
                case SessionStarted started:
                    _session ??= started;
                    break;
                case ToolCalled:
                    _toolCalls++;
                    break;
                case SessionFinished finished:
                    _finished = finished;
                    break;
            }
        }
    }

    public AgentTelemetry ToTelemetry(long? exitCode, Termination termination) =>
        new(_session, _finished, _toolCalls, exitCode, termination);
}
