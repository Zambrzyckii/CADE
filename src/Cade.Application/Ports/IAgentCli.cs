using Cade.Application.Agents;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

public interface IAgentCli
{
    string Name { get; }

    SandboxCommand BuildCommand(AgentInvocation invocation, SecretSet secrets);

    /// <summary>answer is the structured answer the run asked for, or null when it asked for none.</summary>
    IReadOnlyList<AgentEvent> ParseLine(string line, AnswerKind? answer);
}
