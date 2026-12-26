using System.Globalization;
using System.Security.Cryptography;
using Cade.Application.Ports.Runs;
using Cade.Application.Verification;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox.Environments;

public sealed class RunEnvironment(ISandboxRuntime runtime, ILogger<RunEnvironment> logger)
{
    private const int PasswordBytes = 24;

    public static readonly TimeSpan SidecarReadyTimeout = TimeSpan.FromSeconds(60);

    internal TimeSpan ReadyTimeout { get; init; } = SidecarReadyTimeout;

    public async Task<ActiveRunEnvironment> OpenAsync(RunId run, IReadOnlyList<SidecarDefinition> sidecars, CancellationToken ct)
    {
        var network = RunNetworkName.For(run);
        var started = new List<SandboxName>();
        var variables = new Dictionary<string, string>();
        await runtime.CreateNetworkAsync(network, ct);
        var environment = new ActiveRunEnvironment(runtime, logger, network, started, variables);
        try
        {
            foreach (var sidecar in sidecars)
            {
                var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(PasswordBytes));
                var spec = SpecFor(run, network, sidecar, password);
                await StartAsync(spec, ct);
                started.Add(spec.Name);
                variables[sidecar.ConnectionVariable] = WithPassword(value: sidecar.ConnectionValue, password: password);
            }
        }
        catch
        {
            await environment.DisposeAsync();
            throw;
        }

        return environment;
    }

    private static SidecarSpec SpecFor(RunId run, RunNetworkName network, SidecarDefinition sidecar, string password) =>
        new(
            Name: SandboxName.ForSidecar(run, sidecar.Name),
            Run: run,
            Network: network,
            Alias: sidecar.Name,
            Image: sidecar.Image,
            Environment: EnvironmentFor(sidecar, password),
            Ready: sidecar.Ready,
            Tmpfs: sidecar.Tmpfs,
            Limits: sidecar.Limits);

    private static Dictionary<string, string> EnvironmentFor(SidecarDefinition sidecar, string password) =>
        sidecar.Environment.ToDictionary(entry => entry.Key, entry => WithPassword(value: entry.Value, password: password));

    private static string WithPassword(string value, string password) =>
        value.Replace(SidecarDefinition.PasswordPlaceholder, password, StringComparison.Ordinal);

    private async Task StartAsync(SidecarSpec spec, CancellationToken ct)
    {
        using var ready = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ready.CancelAfter(ReadyTimeout);
        try
        {
            await runtime.StartSidecarAsync(spec, ready.Token);
        }
        catch (OperationCanceledException) when (ready.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(
                $"Sidecar {spec.Alias} was not ready within "
                + $"{ReadyTimeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s.");
        }
    }
}
