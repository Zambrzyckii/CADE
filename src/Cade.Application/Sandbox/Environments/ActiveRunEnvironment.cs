using Cade.Application.Ports.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox.Environments;

public sealed class ActiveRunEnvironment : IAsyncDisposable
{
    private readonly ISandboxRuntime _runtime;
    private readonly ILogger _logger;
    private readonly IReadOnlyList<SandboxName> _sidecars;

    internal ActiveRunEnvironment(
        ISandboxRuntime runtime,
        ILogger logger,
        RunNetworkName network,
        IReadOnlyList<SandboxName> sidecars,
        IReadOnlyDictionary<string, string> variables)
    {
        _runtime = runtime;
        _logger = logger;
        _sidecars = sidecars;
        Network = network;
        Variables = variables;
    }

    public RunNetworkName Network { get; }

    public IReadOnlyDictionary<string, string> Variables { get; }

    public async ValueTask DisposeAsync()
    {
        foreach (var sidecar in _sidecars)
        {
            try
            {
                await _runtime.RemoveAsync(sidecar, CancellationToken.None);
            }
            catch (Exception exception)
            {
                Log.SidecarRemovalFailed(_logger, sidecar.Value, exception.Message);
            }
        }

        try
        {
            await _runtime.RemoveNetworkAsync(Network, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.RunNetworkRemovalFailed(_logger, Network.Value, exception.Message);
        }
    }
}
