using Cade.Application.Sandbox;
using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerRunNetworks
{
    public const string Role = "run-network";
    public const string GatewayModeOption = "com.docker.network.bridge.gateway_mode_ipv4";
    public const string GatewayMode = "isolated";

    public static NetworksCreateParameters CreateParameters(RunNetworkName network) =>
        new()
        {
            Name = network.Value,
            Driver = "bridge",
            Internal = true,
            Options = new Dictionary<string, string> { [GatewayModeOption] = GatewayMode },
            Labels = new Dictionary<string, string> { [DockerContainerFactory.RoleLabel] = Role }
        };

    public static NetworksListParameters Filter() =>
        new()
        {
            Filters = new Dictionary<string, IDictionary<string, bool>>
            {
                ["label"] = new Dictionary<string, bool> { [$"{DockerContainerFactory.RoleLabel}={Role}"] = true }
            }
        };
}
