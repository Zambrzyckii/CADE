using System.Net;
using Cade.Adapters.Docker;
using Cade.Application.Sandbox;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace Cade.Tests.Support.Containers;

// The containers and run networks that the startup sweep of a worker would remove, found with the filters of the sweep.
internal static class SandboxLeftovers
{
    public static async Task<IReadOnlyList<string>> FindAsync(CancellationToken ct)
    {
        using var docker = new DockerClientBuilder().Build();
        return [.. await ContainersAsync(docker, ct), .. await NetworksAsync(docker, ct)];
    }

    // Removes only what belongs to runs of this task.
    public static async Task RemoveRunsOfAsync(string slug, CancellationToken ct)
    {
        using var docker = new DockerClientBuilder().Build();
        var prefix = $"{RunResources.Prefix}{slug}-";
        foreach (var container in (await ContainersAsync(docker, ct)).Where(name => IsRunOf(name, prefix)))
        {
            var parameters = new ContainerRemoveParameters { Force = true, RemoveVolumes = true };
            await IgnoreGoneAsync(() => docker.Containers.RemoveContainerAsync(container, parameters, ct));
        }

        foreach (var network in (await NetworksAsync(docker, ct)).Where(name => IsRunOf(name, prefix)))
        {
            await IgnoreGoneAsync(() => RemoveNetworkAsync(docker, network, ct));
        }
    }

    private static bool IsRunOf(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal);

    // The proxy joins every run network, and Docker deletes no network that still holds a container.
    private static async Task RemoveNetworkAsync(DockerClient docker, string network, CancellationToken ct)
    {
        var inspected = await docker.Networks.InspectNetworkAsync(network, cancellationToken: ct);
        foreach (var container in inspected.Containers.Keys)
        {
            var parameters = new NetworkDisconnectParameters { Container = container, Force = true };
            await docker.Networks.DisconnectNetworkAsync(network, parameters, ct);
        }

        await docker.Networks.DeleteNetworkAsync(network, ct);
    }

    // Docker answers with a conflict while it is still removing the container of a killed worker.
    private static async Task IgnoreGoneAsync(Func<Task> remove)
    {
        try
        {
            await remove();
        }
        catch (DockerApiException exception) when (exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
        }
    }

    private static async Task<IReadOnlyList<string>> ContainersAsync(DockerClient docker, CancellationToken ct)
    {
        var names = new List<string>();
        foreach (var filters in DockerFilters.Containers())
        {
            var parameters = new ContainersListParameters { All = true, Filters = filters };
            var containers = await docker.Containers.ListContainersAsync(parameters, ct);
            names.AddRange(containers.Select(container => container.Names[0].TrimStart('/')));
        }

        return names;
    }

    private static async Task<IReadOnlyList<string>> NetworksAsync(DockerClient docker, CancellationToken ct)
    {
        var networks = await docker.Networks.ListNetworksAsync(DockerFilters.Networks(), ct);
        return [.. networks.Select(network => network.Name)];
    }
}
