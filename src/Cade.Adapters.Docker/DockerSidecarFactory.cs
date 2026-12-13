using Cade.Application.Sandbox;
using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerSidecarFactory
{
    private static readonly TimeSpan HealthInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(5);
    private const int HealthRetries = 60;

    public static CreateContainerParameters Create(SidecarSpec spec) =>
        new()
        {
            Name = spec.Name.Value,
            Image = spec.Image.Value,
            Env = [.. spec.Environment.Select(e => $"{e.Key}={e.Value}")],
            Labels = new Dictionary<string, string>
            {
                [DockerContainerFactory.RunLabel] = spec.Run.Value,
                [DockerContainerFactory.RoleLabel] = DockerContainerFactory.SidecarRoleValue
            },
            Healthcheck = new HealthcheckConfig
            {
                Test = ["CMD", .. spec.Ready],
                Interval = HealthInterval,
                Timeout = HealthTimeout,
                Retries = HealthRetries
            },
            HostConfig = new HostConfig
            {
                NetworkMode = spec.Network.Value,
                Memory = spec.Limits.MemoryBytes,
                MemorySwap = spec.Limits.MemoryBytes,
                NanoCPUs = (long)(spec.Limits.Cpus * 1e9),
                Init = true,
                Tmpfs = spec.Tmpfs.ToDictionary(path => path, _ => "")
            },
            NetworkingConfig = new NetworkingConfig
            {
                EndpointsConfig = new Dictionary<string, EndpointSettings>
                {
                    [spec.Network.Value] = new() { Aliases = [spec.Alias] }
                }
            }
        };
}
