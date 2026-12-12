using Cade.Adapters.ClaudeCode;
using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;

namespace Cade.Worker.Agent;

public sealed class AgentRunner(ISandboxRuntime runtime, IAgentCli agentCli, AgentRunnerOptions options, TimeProvider clock)
{
    public async Task<AgentRunResult> RunAsync(AgentRunRequest request, CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        using var timeout = new CancellationTokenSource(options.Timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

        SessionStarted? session = null;
        SessionFinished? finished = null;
        var toolCalls = 0;
        long? exitCode = null;
        var timedOut = false;
        await using var transcript = new StreamWriter(request.TranscriptPath) { AutoFlush = true };
        await using var stderr = new StreamWriter(request.StderrPath) { AutoFlush = true };
        var spec = BuildSpec(request);
        var containerStarted = false;
        try
        {
            await runtime.StartAsync(spec, linked.Token);
            containerStarted = true;
            await foreach (var line in runtime.ReadOutputAsync(spec.Name, linked.Token))
            {
                if (line.Channel == OutputChannel.StdErr)
                {
                    await stderr.WriteLineAsync(line.Text);
                    continue;
                }

                await transcript.WriteLineAsync(line.Text);
                foreach (var agentEvent in agentCli.ParseLine(line.Text))
                {
                    switch (agentEvent)
                    {
                        case SessionStarted s:
                            session ??= s;
                            break;
                        case ToolCalled:
                            toolCalls++;
                            break;
                        case SessionFinished f:
                            finished = f;
                            break;
                    }
                }
            }

            exitCode = await runtime.WaitAsync(spec.Name, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            timedOut = true;
        }
        finally
        {
            if (containerStarted)
            {
                await runtime.RemoveAsync(spec.Name, CancellationToken.None);
            }
            else
            {
                try
                {
                    await runtime.RemoveAsync(spec.Name, CancellationToken.None);
                }
                catch when (!timedOut)
                {
                    // StartAsync is already failing and its exception must reach the caller. After a timeout the
                    // run returns normally, so a removal failure is not swallowed.
                }
            }
        }

        return new AgentRunResult(session, finished, toolCalls, exitCode, timedOut, clock.GetElapsedTime(started));
    }

    private SandboxSpec BuildSpec(AgentRunRequest request)
    {
        var secrets = new SecretSet([new Secret(ClaudeCodeSecretKeys.OAuthToken, request.OAuthToken)]);
        var command = agentCli.BuildCommand(
            new AgentInvocation(request.Prompt, options.Model, options.MaxTurns, options.MaxBudgetUsd), secrets);

        return new(
            Name: SandboxName.For(request.RunId),
            Run: request.RunId,
            Image: ImageReference.Parse(options.Image),
            Command: command,
            Workspace: WorkspaceLocation.Parse(request.Workspace.Path),
            Harness: new HarnessLocation(options.HarnessHostPath),
            Limits: new ResourceLimits(options.MemoryBytes, options.Cpus));
    }
}
