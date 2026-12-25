using System.Globalization;
using Cade.Adapters.ClaudeCode.Answers;
using Cade.Adapters.ClaudeCode.StreamJson;
using Cade.Application.Agents;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;

namespace Cade.Adapters.ClaudeCode;

internal sealed class ClaudeCodeCli : IAgentCli
{
    public const int BashDefaultTimeoutMs = 600_000;
    public const int BashMaxTimeoutMs = 1_800_000;

    public string Name => "Claude Code";

    public SandboxCommand BuildCommand(AgentInvocation invocation, SecretSet secrets)
    {
        List<string> arguments =
        [
            "claude", "-p", invocation.Prompt,
            "--output-format", "stream-json",
            "--verbose",
            "--model", invocation.Model,
            "--effort", invocation.Effort,
            "--max-turns", invocation.MaxTurns.ToString(CultureInfo.InvariantCulture),
            "--max-budget-usd", invocation.MaxBudgetUsd.ToString(CultureInfo.InvariantCulture)
        ];
        if (invocation.Answer is { } answer)
        {
            arguments.AddRange(["--json-schema", StructuredAnswers.SchemaFor(answer)]);
        }

        arguments.AddRange(["--permission-mode", "bypassPermissions"]);

        return new SandboxCommand(
            arguments,
            new Dictionary<string, string>
            {
                [ClaudeCodeSecretKeys.OAuthToken.Value] = secrets.Get(ClaudeCodeSecretKeys.OAuthToken).Value,
                ["BASH_DEFAULT_TIMEOUT_MS"] = BashDefaultTimeoutMs.ToString(CultureInfo.InvariantCulture),
                ["BASH_MAX_TIMEOUT_MS"] = BashMaxTimeoutMs.ToString(CultureInfo.InvariantCulture)
            });
    }

    public IReadOnlyList<AgentEvent> ParseLine(string line, AnswerKind? answer) => StreamJsonParser.Parse(line, answer);
}
