using System.Globalization;
using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;

namespace Cade.Adapters.ClaudeCode;

internal sealed class ClaudeCodeCli : IAgentCli
{
    public string Name => "Claude Code";

    public SandboxCommand BuildCommand(AgentInvocation invocation, SecretSet secrets) =>
        new(
            [
                "claude", "-p", invocation.Prompt,
                "--output-format", "stream-json",
                "--verbose",
                "--model", invocation.Model,
                "--max-turns", invocation.MaxTurns.ToString(CultureInfo.InvariantCulture),
                "--max-budget-usd", invocation.MaxBudgetUsd.ToString(CultureInfo.InvariantCulture),
                "--permission-mode", "bypassPermissions"
            ],
            new Dictionary<string, string>
            {
                [ClaudeCodeSecretKeys.OAuthToken.Name] = secrets.Get(ClaudeCodeSecretKeys.OAuthToken).Value
            });

    public IReadOnlyList<AgentEvent> ParseLine(string line) => StreamJsonParser.Parse(line);
}
