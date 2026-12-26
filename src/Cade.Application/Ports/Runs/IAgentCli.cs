using Cade.Application.Agents;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports.Runs;

public interface IAgentCli
{
    string Name { get; }

    SandboxCommand BuildCommand(AgentInvocation invocation, SecretSet secrets);

    IReadOnlyList<AgentEvent> ParseLine(string line, AnswerKind? answer);
}
