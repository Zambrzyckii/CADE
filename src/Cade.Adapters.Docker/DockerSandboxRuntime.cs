using System.Runtime.CompilerServices;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Errors;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Docker;

internal sealed class DockerSandboxRuntime(IDockerClient docker, IOptions<DockerSandboxOptions> options) : ISandboxRuntime
{
    private const string HealthyStatus = "healthy";
    private const string UnhealthyStatus = "unhealthy";

    private static readonly TimeSpan HealthPollInterval = TimeSpan.FromMilliseconds(500);

    private static readonly ContainerRemoveParameters RemoveParameters = new() { Force = true, RemoveVolumes = true };

    public string Name => "docker";

    public async Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct)
    {
        var inspected = await DockerCalls.Guard(async () =>
        {
            try
            {
                return await docker.Images.InspectImageAsync(image.Value, ct);
            }
            catch (DockerImageNotFoundException exception)
            {
                throw new UnavailableException(
                    $"Sandbox image '{image.Value}' is not built. Run scripts/build-sandbox-image.sh.", exception);
            }
        });
        return new SandboxImage(image, inspected.ID);
    }

    public async Task StartAsync(SandboxSpec spec, CancellationToken ct) =>
        await CreateThenAsync(
            create: () => CreateContainerAsync(spec, ct),
            use: () => StartContainerAsync(spec.Name, ct),
            cleanup: () => RemoveAsync(spec.Name, CancellationToken.None));

    /// <summary>
    /// The create of the sidecar is part of the use, so a failed create removes the container like a failed start.
    /// No caller removes a sidecar whose start threw, because RunEnvironment records it only after this method returns.
    /// A sandbox differs, because SandboxSession removes it after <see cref="StartAsync"/> throws.
    /// </summary>
    public async Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) =>
        await CleanUpOnFailureAsync(
            use: async () =>
            {
                await CreateSidecarAsync(spec, ct);
                await StartContainerAsync(spec.Name, ct);
                await WaitUntilHealthyAsync(spec, ct);
            },
            cleanup: () => RemoveAsync(spec.Name, CancellationToken.None));

    public async IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, [EnumeratorCancellation] CancellationToken ct)
    {
        using var stream = await DockerCalls.Guard(() => docker.Containers.GetContainerLogsAsync(
            name.Value,
            new ContainerLogsParameters { Follow = true, ShowStdout = true, ShowStderr = true },
            ct));

        await foreach (var line in DockerOutputReader.ReadAsync(stream, ct))
        {
            yield return line;
        }
    }

    public async Task<long> WaitAsync(SandboxName name, CancellationToken ct)
    {
        var response = await DockerCalls.Guard(() => docker.Containers.WaitContainerAsync(name.Value, ct));
        return response.StatusCode;
    }

    public async Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        await DockerCalls.Guard(async () =>
        {
            try
            {
                await docker.Containers.RemoveContainerAsync(name.Value, RemoveParameters, ct);
            }
            catch (DockerContainerNotFoundException)
            {
            }
        });
    }

    public async Task<int> RemoveAllAsync(CancellationToken ct)
    {
        var removed = 0;
        foreach (var filters in DockerFilters.Containers())
        {
            var containers = await DockerCalls.Guard(() => docker.Containers.ListContainersAsync(
                new ContainersListParameters { All = true, Filters = filters }, ct));
            foreach (var container in containers)
            {
                await DockerCalls.Guard(async () =>
                {
                    try
                    {
                        await docker.Containers.RemoveContainerAsync(container.ID, RemoveParameters, ct);
                        removed++;
                    }
                    catch (DockerContainerNotFoundException)
                    {
                    }
                });
            }
        }

        return removed;
    }

    public async Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) =>
        await CreateThenAsync(
            create: () => CreateRunNetworkAsync(network, ct),
            use: () => ConnectProxyAsync(network, ct),
            cleanup: () => DeleteNetworkAsync(network.Value, CancellationToken.None));

    public async Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) =>
        await DeleteNetworkAsync(network.Value, ct);

    public async Task<int> RemoveAllNetworksAsync(CancellationToken ct)
    {
        var networks = await DockerCalls.Guard(() => docker.Networks.ListNetworksAsync(DockerFilters.Networks(), ct));
        var removed = 0;
        foreach (var network in networks)
        {
            if (await DeleteNetworkAsync(network.Name, ct))
            {
                removed++;
            }
        }

        return removed;
    }

    private static async Task CreateThenAsync(Func<Task> create, Func<Task> use, Func<Task> cleanup)
    {
        await create();
        await CleanUpOnFailureAsync(use: use, cleanup: cleanup);
    }

    private static async Task CleanUpOnFailureAsync(Func<Task> use, Func<Task> cleanup)
    {
        try
        {
            await use();
        }
        catch
        {
            await cleanup();
            throw;
        }
    }

    private async Task CreateContainerAsync(SandboxSpec spec, CancellationToken ct) =>
        await DockerCalls.Guard(
            () => docker.Containers.CreateContainerAsync(DockerContainerFactory.Create(spec, options.Value), ct));

    private async Task StartContainerAsync(SandboxName name, CancellationToken ct) =>
        await DockerCalls.Guard(() => docker.Containers.StartContainerAsync(name.Value, new ContainerStartParameters(), ct));

    private async Task CreateSidecarAsync(SidecarSpec spec, CancellationToken ct) =>
        await DockerCalls.Guard(async () =>
        {
            try
            {
                await docker.Containers.CreateContainerAsync(DockerSidecarFactory.Create(spec), ct);
            }
            catch (DockerImageNotFoundException exception)
            {
                throw new UnavailableException(
                    $"Sidecar image '{spec.Image.Value}' is not on this machine. Run docker pull {spec.Image.Value}.",
                    exception);
            }
        });

    private async Task WaitUntilHealthyAsync(SidecarSpec spec, CancellationToken ct)
    {
        while (true)
        {
            var inspected = await DockerCalls.Guard(() => docker.Containers.InspectContainerAsync(spec.Name.Value, ct));
            var state = inspected.State ?? throw new InvalidOperationException($"Sidecar {spec.Alias} has no state.");
            var health = state.Health?.Status;
            if (health == HealthyStatus)
            {
                return;
            }

            if (!state.Running)
            {
                throw NotReady(spec, $"{state.Status} with exit code {state.ExitCode}");
            }

            if (health == UnhealthyStatus)
            {
                throw NotReady(spec, UnhealthyStatus);
            }

            await Task.Delay(HealthPollInterval, ct);
        }
    }

    private static UnavailableException NotReady(SidecarSpec spec, string state) =>
        new($"Sidecar {spec.Alias} did not become ready: {state}");

    private async Task CreateRunNetworkAsync(RunNetworkName network, CancellationToken ct) =>
        await DockerCalls.Guard(() => docker.Networks.CreateNetworkAsync(DockerRunNetworks.CreateParameters(network), ct));

    private async Task ConnectProxyAsync(RunNetworkName network, CancellationToken ct) =>
        await DockerCalls.Guard(
            () => docker.Networks.ConnectNetworkAsync(
                network.Value, new NetworkConnectParameters { Container = options.Value.ProxyContainer }, ct),
            $"The egress proxy container '{options.Value.ProxyContainer}' could not join run network '{network.Value}'. "
            + "Start it with docker compose -f deploy/compose.yaml up -d --wait.");

    private async Task<bool> DeleteNetworkAsync(string network, CancellationToken ct)
    {
        await DockerCalls.Guard(async () =>
        {
            try
            {
                await docker.Networks.DisconnectNetworkAsync(
                    network, new NetworkDisconnectParameters { Container = options.Value.ProxyContainer, Force = true }, ct);
            }
            catch (DockerApiException)
            {
            }
        });

        return await DockerCalls.Guard(async () =>
        {
            try
            {
                await docker.Networks.DeleteNetworkAsync(network, ct);
                return true;
            }
            catch (DockerNetworkNotFoundException)
            {
                return false;
            }
        });
    }
}
