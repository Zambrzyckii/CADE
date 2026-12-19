using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerFilters
{
    public static IReadOnlyList<IDictionary<string, IDictionary<string, bool>>> Containers() =>
    [
        RoleFilter(DockerContainerFactory.AgentRoleValue),
        RoleFilter(DockerContainerFactory.VerifierRoleValue),
        RoleFilter(DockerContainerFactory.SidecarRoleValue),
        RoleFilter(DockerContainerFactory.RetiredAgentRoleValue)
    ];

    public static NetworksListParameters Networks() => new() { Filters = RoleFilter(DockerRunNetworks.Role) };

    private static Dictionary<string, IDictionary<string, bool>> RoleFilter(string role) =>
        new Dictionary<string, IDictionary<string, bool>>
        {
            ["label"] = new Dictionary<string, bool> { [$"{DockerContainerFactory.RoleLabel}={role}"] = true }
        };
}
