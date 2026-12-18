using Cade.Domain.Agents;
using Cade.Domain.Reviews;

namespace Cade.Application.Agents;

public sealed class AgentEventAccumulator
{
    private SessionStarted? _session;
    private SessionFinished? _finished;
    private ReviewVerdict? _verdict;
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
                case VerdictReturned returned:
                    _verdict = returned.Verdict;
                    break;
            }
        }
    }

    public AgentTelemetry ToTelemetry(long? exitCode, Termination termination) =>
        new(
            Session: _session,
            Finished: _finished,
            ToolCalls: _toolCalls,
            ExitCode: exitCode,
            Termination: termination,
            Verdict: _verdict);
}
