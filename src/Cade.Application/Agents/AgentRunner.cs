using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

public sealed class AgentRunner(
    IAgentCli cli, IRunOutputStore outputs, SandboxSession session, RunEnvironment environments,
    IOptions<SandboxOptions> sandbox)
{
    public async Task<AgentTelemetry> RunAsync(AgentRunRequest request, CancellationToken ct)
    {
        await using var environment = await environments.OpenAsync(request.Run, request.Sidecars, ct);
        var command = cli.BuildCommand(request.Profile.ToInvocation(request.Prompt), request.Secrets);
        var spec = new SandboxSpec(
            Name: SandboxName.For(request.Run),
            Run: request.Run,
            Image: request.Image,
            Command: command with { Environment = WithRunVariables(command.Environment, environment, request.Project.Value) },
            Workspace: request.Workspace,
            Harness: request.Harness,
            Limits: new ResourceLimits(sandbox.Value.MemoryBytes, sandbox.Value.Cpus),
            Network: environment.Network,
            Role: SandboxRole.Agent,
            Handoff: request.Handoff);
        var events = new AgentEventAccumulator();
        await using var output = await outputs.OpenAsync(request.Run, ct);
        var exit = await session.RunAsync(spec, async line =>
        {
            await output.WriteAsync(line);
            if (line.Channel == OutputChannel.StdOut)
            {
                events.AddRange(cli.ParseLine(line.Text));
            }
        }, request.Profile.Timeout, request.Secrets, ct);
        return events.ToTelemetry(exit.ExitCode, exit.Termination);
    }

    private static Dictionary<string, string> WithRunVariables(
        IReadOnlyDictionary<string, string> command, ActiveRunEnvironment environment, string project)
    {
        var merged = new Dictionary<string, string>(command);
        var added = environment.Variables.Append(new KeyValuePair<string, string>(SandboxLayout.ProjectVariable, project));
        foreach (var (name, value) in added)
        {
            if (!merged.TryAdd(name, value))
            {
                throw new InvalidOperationException($"The variable {name} is already set by the agent command.");
            }
        }

        return merged;
    }
}
