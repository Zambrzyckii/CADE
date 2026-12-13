using Cade.Application.Ports;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox;

public sealed class RunEnvironment(ISandboxRuntime runtime, ILogger<RunEnvironment> logger)
{
    public async Task<OpenRunEnvironment> OpenAsync(RunId run, CancellationToken ct)
    {
        var network = RunNetworkName.For(run);
        await runtime.CreateNetworkAsync(network, ct);
        return new OpenRunEnvironment(runtime, logger, network);
    }
}
