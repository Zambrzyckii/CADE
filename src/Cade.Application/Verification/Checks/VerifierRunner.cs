using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Sandbox.Session;
using Cade.Application.Workspaces;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Verification.Checks;

public sealed class VerifierRunner(
    IWorkspaceStore workspaces, RunEnvironment environments, SandboxSession session, IRunOutputStore outputs,
    IHarness harness, IOptions<SandboxOptions> sandbox, TimeProvider clock, ILogger<VerifierRunner> logger)
{
    public const int MaxOutputBytes = 64 * 1024;

    /// <summary>
    /// Added to the timeout of a check before the session stops its container.
    /// cade-check stops the check first.
    /// </summary>
    public static readonly TimeSpan ContainerGrace = TimeSpan.FromSeconds(60);

    public async Task<VerifierRun> RunAsync(VerifierRunRequest request, CancellationToken ct)
    {
        var run = RunId.For(request.Spec.Id, clock.GetUtcNow(), RunRole.Verifier, request.Sequence);
        var checkout = await workspaces.CheckOutAsync(request.Source, request.Commit, run, ct);
        try
        {
            await using var environment = await environments.OpenAsync(run, request.Sidecars, ct);
            await using var output = await outputs.OpenAsync(run, ct);
            var variables = new Dictionary<string, string>(environment.Variables);
            if (!variables.TryAdd(SandboxLayout.ProjectVariable, request.Project.Project))
            {
                throw new InvalidOperationException($"The variable {SandboxLayout.ProjectVariable} is already set by a sidecar.");
            }

            var results = new List<CheckResult>();
            foreach (var (check, rung) in ChecksOf(request.Project))
            {
                results.Add(await RunCheckAsync(run, check, rung, checkout, environment.Network, variables, output, ct));
            }

            return new VerifierRun(run, results);
        }
        finally
        {
            Discard(checkout, run);
        }
    }

    private static IEnumerable<(CheckCommand Check, CheckRung Rung)> ChecksOf(VerificationRules project) =>
        project.Checks.Select(check => (check, CheckRung.Checks))
            .Concat(project.Architecture.Select(check => (check, CheckRung.Architecture)));

    private async Task<CheckResult> RunCheckAsync(
        RunId run, CheckCommand check, CheckRung rung, Workspace checkout, RunNetworkName network,
        IReadOnlyDictionary<string, string> variables, IRunOutput output, CancellationToken ct)
    {
        var spec = new SandboxSpec(
            Name: SandboxName.ForCheck(run, check.Name),
            Run: run,
            Image: ImageReference.Parse(sandbox.Value.Image),
            Command: new SandboxCommand([SandboxLayout.CheckCommand, check.Name], variables),
            Workspace: checkout.Location,
            Harness: harness.Location,
            Limits: new ResourceLimits(sandbox.Value.MemoryBytes, sandbox.Value.Cpus),
            Network: network,
            Role: SandboxRole.Verifier);
        var tail = new OutputTail(MaxOutputBytes);
        var exit = await session.RunAsync(
            spec,
            async line =>
            {
                await output.WriteAsync(line);
                if (line.Channel == OutputChannel.StdOut)
                {
                    tail.Add(line.Text);
                }
            },
            TimeSpan.FromSeconds(check.TimeoutSeconds) + ContainerGrace,
            SecretSet.Empty,
            ct);
        var status = exit.Termination == Termination.TimedOut
            ? CheckStatus.TimedOut
            : exit.ExitCode == 0 ? CheckStatus.Passed : CheckStatus.Failed;
        return new CheckResult(check.Name, rung, status, exit.ExitCode, tail.ToString());
    }

    private void Discard(Workspace checkout, RunId run)
    {
        if (WorkspaceCleanup.TryDeleteWorkspace(workspaces, checkout) is { } failure)
        {
            Log.CheckoutDiscardFailed(logger: logger, run: run.Value, error: failure);
        }
    }
}
