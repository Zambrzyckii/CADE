using System.Text;
using Cade.Adapters.Docker;
using Cade.Application.Sandbox.Environments;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace Cade.Tests.Support.Containers;

public sealed class NetworkProbe : IAsyncDisposable
{
    private const string RoleLabel = "cade.role";
    private const string Role = "probe";

    private readonly IDockerClient _docker;

    private NetworkProbe(IDockerClient docker, string name)
    {
        _docker = docker;
        Name = name;
    }

    public string Name { get; }

    public static async Task<ProbeResult> RunAsync(
        IDockerClient docker, string image, RunNetworkName network, IReadOnlyList<string> command, CancellationToken ct)
    {
        await using var probe = await StartAsync(docker, image, network, command, ct);
        var exit = (await docker.Containers.WaitContainerAsync(probe.Name, ct)).StatusCode;
        return new ProbeResult(exit, await probe.ReadStdOutAsync(ct));
    }

    public static async Task<NetworkProbe> StartAsync(
        IDockerClient docker, string image, RunNetworkName network, IReadOnlyList<string> command, CancellationToken ct)
    {
        var name = "cade-probe-" + Guid.NewGuid().ToString("N");
        var probe = new NetworkProbe(docker, name);
        try
        {
            await docker.Containers.CreateContainerAsync(
                new CreateContainerParameters
                {
                    Name = name,
                    Image = image,
                    Cmd = [.. command],
                    Labels = new Dictionary<string, string> { [RoleLabel] = Role },
                    HostConfig = new HostConfig { NetworkMode = network.Value },
                },
                ct);
            await docker.Containers.StartContainerAsync(name, new ContainerStartParameters(), ct);
            return probe;
        }
        catch
        {
            await probe.DisposeAsync();
            throw;
        }
    }

    public async Task<string> AddressOnAsync(RunNetworkName network, CancellationToken ct)
    {
        var inspected = await _docker.Containers.InspectContainerAsync(Name, ct);
        var networks = inspected.NetworkSettings?.Networks
            ?? throw new InvalidOperationException($"Probe {Name} has no networks.");
        return networks[network.Value].IPAddress;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _docker.Containers.RemoveContainerAsync(
                Name, new ContainerRemoveParameters { Force = true }, CancellationToken.None);
        }
        catch (DockerContainerNotFoundException)
        {
        }
    }

    private async Task<string> ReadStdOutAsync(CancellationToken ct)
    {
        using var stream = await _docker.Containers.GetContainerLogsAsync(
            Name, new ContainerLogsParameters { ShowStdout = true }, ct);
        var text = new StringBuilder();
        await foreach (var line in DockerOutputReader.ReadAsync(stream, ct))
        {
            text.Append(line.Text).Append('\n');
        }

        return text.ToString();
    }
}

public sealed record ProbeResult(long ExitCode, string StdOut);
