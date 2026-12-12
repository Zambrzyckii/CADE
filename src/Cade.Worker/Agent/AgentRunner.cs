using Cade.Adapters.ClaudeCode;
using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;
using Cade.Worker.Sandbox;

namespace Cade.Worker.Agent;

public sealed class AgentRunner(ISandboxRuntime runtime, IAgentCli agentCli, AgentRunnerOptions options, TimeProvider clock)
{
    private const string NoProxy = "localhost,127.0.0.1";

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
        SandboxHandle? handle = null;
        try
        {
            handle = await runtime.StartAsync(spec, linked.Token);
            await foreach (var line in runtime.ReadOutputAsync(handle, linked.Token))
            {
                if (line.Stream == OutputStream.StdErr)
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

            exitCode = (await runtime.WaitAsync(handle, linked.Token)).ExitCode;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            timedOut = true;
        }
        finally
        {
            if (handle is not null)
            {
                await runtime.RemoveAsync(handle, CancellationToken.None);
            }
            else
            {
                try
                {
                    await runtime.RemoveAsync(new SandboxHandle(spec.Name), CancellationToken.None);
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
        var environment = new Dictionary<string, string>(command.Environment)
        {
            ["HTTPS_PROXY"] = options.ProxyUrl,
            ["HTTP_PROXY"] = options.ProxyUrl,
            ["https_proxy"] = options.ProxyUrl,
            ["http_proxy"] = options.ProxyUrl,
            ["NO_PROXY"] = NoProxy,
            ["no_proxy"] = NoProxy
        };

        return new(
            Name: "cade-run-" + request.RunId,
            Image: options.Image,
            Command: command.Arguments,
            WorkspaceHostPath: request.Workspace.Path,
            HarnessHostPath: options.HarnessHostPath,
            Environment: environment,
            Network: options.Network,
            MemoryBytes: options.MemoryBytes,
            Cpus: options.Cpus,
            Labels: new Dictionary<string, string> { ["cade.run-id"] = request.RunId });
    }
}
