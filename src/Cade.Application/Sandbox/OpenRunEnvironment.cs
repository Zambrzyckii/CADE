using Cade.Application.Ports;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox;

public sealed class OpenRunEnvironment : IAsyncDisposable
{
    private readonly ISandboxRuntime _runtime;
    private readonly ILogger _logger;

    internal OpenRunEnvironment(ISandboxRuntime runtime, ILogger logger, RunNetworkName network)
    {
        _runtime = runtime;
        _logger = logger;
        Network = network;
    }

    public RunNetworkName Network { get; }

    public IReadOnlyDictionary<string, string> Variables { get; } = new Dictionary<string, string>();

    public async ValueTask DisposeAsync()
    {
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
