using Cade.Application.Ports.Runs;
using Cade.Application.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Application.Telemetry;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

public sealed class AgentRunner(
    IAgentCli cli, IRunOutputStore outputs, SandboxSession session, RunEnvironment environments,
    IOptions<SandboxOptions> sandbox)
{
    public async Task<RunOutcome?> RunAsync(RunContext context, HandoffLocation? handoff, CancellationToken ct)
    {
        var agent = await RunAsync(RequestFor(context, handoff), ct);
        context.Run.RecordTelemetry(agent);
        return OutcomeOf(agent);
    }

    public async Task<AgentTelemetry> RunAsync(AgentRunRequest request, CancellationToken ct)
    {
        await using var environment = await environments.OpenAsync(request.Run, request.Sidecars, ct);
        Spans.MarkEnvironmentReady();
        var command = cli.BuildCommand(request.Profile.ToInvocation(request.Prompt), request.Secrets);
        var spec = new SandboxSpec(
            Name: SandboxName.For(request.Run),
            Run: request.Run,
            Image: request.Image,
            Command: command with { Environment = WithRunVariables(command.Environment, environment, request) },
            Workspace: request.Workspace,
            Harness: request.Harness,
            Limits: new ResourceLimits(sandbox.Value.MemoryBytes, sandbox.Value.Cpus),
            Network: environment.Network,
            Role: SandboxRole.Agent,
            Handoff: request.Handoff);
        var events = new AgentEventAccumulator();
        await using var output = await outputs.OpenAsync(request.Run, ct);
        var printed = false;
        var exit = await session.RunAsync(spec, async line =>
        {
            if (!printed)
            {
                printed = true;
                Spans.MarkFirstOutput();
            }

            await output.WriteAsync(line);
            if (line.Channel == OutputChannel.StdOut)
            {
                var parsed = cli.ParseLine(line.Text, request.Profile.Answer);
                events.AddRange(parsed);
                foreach (var agentEvent in parsed)
                {
                    request.Events.Publish(agentEvent);
                }
            }
        }, request.Profile.Timeout, request.Secrets, ct);
        return events.ToTelemetry(exit.ExitCode, exit.Termination);
    }

    private static AgentRunRequest RequestFor(RunContext context, HandoffLocation? handoff)
    {
        var (prepared, shape) = (context.Prepared, context.Shape);
        return new AgentRunRequest(
            Run: context.Run.Id,
            Kind: context.Run.Kind,
            Prompt: prepared.Prompt,
            Workspace: shape.Workspace ? context.Workspace.Location : null,
            Harness: prepared.Harness,
            Secrets: prepared.Secrets,
            Image: prepared.Image.Reference,
            Profile: context.Profile,
            Project: ProjectName.Parse(prepared.VerificationRules.Project),
            Sidecars: shape.Sidecars ? prepared.Sidecars : [],
            Handoff: handoff,
            Events: context.Events);
    }

    private static RunOutcome? OutcomeOf(AgentTelemetry agent) => agent switch
    {
        { Termination: Termination.TimedOut } => RunOutcome.TimedOut,
        { FinishedCleanly: false } => RunOutcome.AgentFailed,
        _ => null,
    };

    private static Dictionary<string, string> WithRunVariables(
        IReadOnlyDictionary<string, string> command, ActiveRunEnvironment environment, AgentRunRequest request)
    {
        var merged = new Dictionary<string, string>(command);
        var added = environment.Variables
            .Append(new KeyValuePair<string, string>(SandboxLayout.ProjectVariable, request.Project.Value))
            .Append(new KeyValuePair<string, string>(SandboxLayout.RunKindVariable, RunKindNames.Name(request.Kind)));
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
