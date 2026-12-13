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
    public string Name => "docker";

    public async Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct)
    {
        try
        {
            var inspected = await docker.Images.InspectImageAsync(image.Value, ct);
            return new SandboxImage(image, inspected.ID);
        }
        catch (DockerImageNotFoundException exception)
        {
            throw new InvalidInputException(
                $"Sandbox image '{image.Value}' is not built. Run scripts/build-sandbox-image.sh.", exception);
        }
    }

    public async Task StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        await docker.Containers.CreateContainerAsync(DockerContainerFactory.Create(spec, options.Value), ct);
        try
        {
            await docker.Containers.StartContainerAsync(spec.Name.Value, new ContainerStartParameters(), ct);
        }
        catch
        {
            await RemoveAsync(spec.Name, CancellationToken.None);
            throw;
        }
    }

    public async IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, [EnumeratorCancellation] CancellationToken ct)
    {
        using var stream = await docker.Containers.GetContainerLogsAsync(
            name.Value,
            new ContainerLogsParameters { Follow = true, ShowStdout = true, ShowStderr = true },
            ct);

        await foreach (var line in DockerOutputReader.ReadAsync(stream, ct))
        {
            yield return line;
        }
    }

    public async Task<long> WaitAsync(SandboxName name, CancellationToken ct)
    {
        var response = await docker.Containers.WaitContainerAsync(name.Value, ct);
        return response.StatusCode;
    }

    public async Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        try
        {
            await docker.Containers.RemoveContainerAsync(name.Value, new ContainerRemoveParameters { Force = true }, ct);
        }
        catch (DockerContainerNotFoundException)
        {
        }
    }

    public async Task<int> RemoveAllAsync(CancellationToken ct)
    {
        var sandboxes = await docker.Containers.ListContainersAsync(
            new ContainersListParameters { All = true, Filters = SandboxFilter() }, ct);
        var removed = 0;
        foreach (var sandbox in sandboxes)
        {
            try
            {
                await docker.Containers.RemoveContainerAsync(sandbox.ID, new ContainerRemoveParameters { Force = true }, ct);
                removed++;
            }
            catch (DockerContainerNotFoundException)
            {
            }
        }

        return removed;
    }

    internal static IDictionary<string, IDictionary<string, bool>> SandboxFilter() =>
        new Dictionary<string, IDictionary<string, bool>>
        {
            ["label"] = new Dictionary<string, bool> { [$"{DockerContainerFactory.RoleLabel}={DockerContainerFactory.SandboxRole}"] = true }
        };
}
