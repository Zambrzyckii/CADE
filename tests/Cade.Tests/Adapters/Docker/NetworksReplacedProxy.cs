using System.Reflection;
using Docker.DotNet;

namespace Cade.Tests.Adapters.Docker;

public class NetworksReplacedProxy : DispatchProxy
{
    public IDockerClient Inner { get; set; } = null!;

    public INetworkOperations Networks { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == "get_" + nameof(IDockerClient.Networks) ? Networks : targetMethod.Invoke(Inner, args);
}
