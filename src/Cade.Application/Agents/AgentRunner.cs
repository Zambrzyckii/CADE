using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

public sealed class AgentRunner(
    IAgentCli cli, IRunOutputStore outputs, SandboxSession session, RunEnvironment environments,
    IOptions<AgentOptions> agent, IOptions<SandboxOptions> sandbox)
{
    public async Task<AgentTelemetry> RunAsync(AgentRunRequest request, CancellationToken ct)
    {
        await using var environment = await environments.OpenAsync(request.Run, ct);
        var spec = new SandboxSpec(
            SandboxName.For(request.Run), request.Run, request.Image,
            cli.BuildCommand(agent.Value.ToInvocation(request.Prompt), request.Secrets),
            request.Workspace, request.Harness, sandbox.Value.ToLimits(), environment.Network, SandboxRole.Agent);
        var events = new AgentEventAccumulator();
        await using var output = await outputs.OpenAsync(request.Run, ct);
        var exit = await session.RunAsync(spec, async line =>
        {
            await output.WriteAsync(line);
            if (line.Channel == OutputChannel.StdOut)
            {
                events.AddRange(cli.ParseLine(line.Text));
            }
        }, agent.Value.Timeout, request.Secrets, ct);
        return events.ToTelemetry(exit.ExitCode, exit.Termination);
    }
}
