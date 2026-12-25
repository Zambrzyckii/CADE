using System.Reflection;
using Docker.DotNet;

namespace Cade.Tests.Adapters.Docker;

public class ConnectFailsProxy : DispatchProxy
{
    public INetworkOperations Inner { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == nameof(INetworkOperations.ConnectNetworkAsync)
            ? Task.FromException(new HttpRequestException("connection to the daemon was lost"))
            : targetMethod.Invoke(Inner, args);
}
