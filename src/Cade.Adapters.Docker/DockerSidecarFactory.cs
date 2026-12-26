using Cade.Application.Sandbox.Environments;
using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerSidecarFactory
{
    private const int HealthRetries = 60;
    private static readonly TimeSpan HealthInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(5);

    public static CreateContainerParameters Create(SidecarSpec spec) =>
        new()
        {
            Name = spec.Name.Value,
            Image = spec.Image.Value,
            Env = [.. spec.Environment.Select(e => $"{e.Key}={e.Value}")],

            // RemoveAllAsync finds the container by its role label. The run label says which run it belongs to.
            Labels = new Dictionary<string, string>
            {
                [DockerContainerFactory.RunLabel] = spec.Run.Value,
                [DockerContainerFactory.RoleLabel] = DockerContainerFactory.SidecarRoleValue
            },

            // Docker runs the ready command of the sidecar, and the runtime waits until Docker calls the container healthy.
            Healthcheck = new HealthcheckConfig
            {
                Test = ["CMD", .. spec.Ready],
                Interval = HealthInterval,
                Timeout = HealthTimeout,
                Retries = HealthRetries
            },

            // The tmpfs paths live in memory. WithLimits adds the run network, the memory and CPU limits and an init process.
            HostConfig = DockerContainerFactory.WithLimits(
                new HostConfig { Tmpfs = spec.Tmpfs.ToDictionary(path => path, _ => "") }, spec.Network, spec.Limits),

            // The alias is the name under which the other containers of the run network reach the sidecar.
            NetworkingConfig = new NetworkingConfig
            {
                EndpointsConfig = new Dictionary<string, EndpointSettings>
                {
                    [spec.Network.Value] = new() { Aliases = [spec.Alias] }
                }
            }
        };
}
