using System.Runtime.CompilerServices;
using System.Text;
using Docker.DotNet;
using Docker.DotNet.Models;

namespace Apss.Worker.Sandbox;

public sealed class DockerSandboxRuntime(IDockerClient docker) : ISandboxRuntime
{
    private const string RoleLabel = "apss.role";

    public async Task<SandboxHandle> StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        var binds = new List<string> { $"{spec.WorkspaceHostPath}:/workspace:rw" };
        if (spec.HarnessHostPath is not null)
        {
            binds.Add($"{spec.HarnessHostPath}:/harness:ro");
        }

        var labels = new Dictionary<string, string>(spec.Labels) { [RoleLabel] = "sandbox" };

        var created = await docker.Containers.CreateContainerAsync(
            new CreateContainerParameters
            {
                Name = spec.Name,
                Image = spec.Image,
                Cmd = [.. spec.Command],
                Env = [.. spec.Environment.Select(e => $"{e.Key}={e.Value}")],
                Labels = labels,
                Tty = false,
                HostConfig = new HostConfig
                {
                    Binds = binds,
                    NetworkMode = spec.Network,
                    Memory = spec.MemoryBytes,
                    MemorySwap = spec.MemoryBytes,
                    NanoCPUs = (long)(spec.Cpus * 1e9),
                    Init = true
                }
            },
            ct);

        var handle = new SandboxHandle(created.ID);
        try
        {
            await docker.Containers.StartContainerAsync(created.ID, new ContainerStartParameters(), ct);
        }
        catch
        {
            await RemoveAsync(handle, CancellationToken.None);
            throw;
        }

        return handle;
    }

    public async IAsyncEnumerable<OutputLine> ReadOutputAsync(
        SandboxHandle handle,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var stream = await docker.Containers.GetContainerLogsAsync(
            handle.ContainerId,
            new ContainerLogsParameters { Follow = true, ShowStdout = true, ShowStderr = true },
            ct);

        var decoders = new Dictionary<MultiplexedStream.TargetStream, Decoder>();
        var pending = new Dictionary<MultiplexedStream.TargetStream, StringBuilder>();
        var buffer = new byte[8192];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];

        while (true)
        {
            var read = await stream.ReadOutputAsync(buffer, 0, buffer.Length, ct);
            if (read.EOF)
            {
                break;
            }

            if (read.Target is not (MultiplexedStream.TargetStream.StandardOut or MultiplexedStream.TargetStream.StandardError))
            {
                continue;
            }

            if (!decoders.TryGetValue(read.Target, out var decoder))
            {
                decoder = Encoding.UTF8.GetDecoder();
                decoders[read.Target] = decoder;
                pending[read.Target] = new StringBuilder();
            }

            var text = pending[read.Target];
            var count = decoder.GetChars(buffer, 0, read.Count, chars, 0);
            for (var i = 0; i < count; i++)
            {
                if (chars[i] == '\n')
                {
                    yield return new OutputLine(ToStream(read.Target), text.ToString());
                    text.Clear();
                }
                else
                {
                    text.Append(chars[i]);
                }
            }
        }

        foreach (var (target, text) in pending)
        {
            if (text.Length > 0)
            {
                yield return new OutputLine(ToStream(target), text.ToString());
            }
        }
    }

    public async Task<SandboxExit> WaitAsync(SandboxHandle handle, CancellationToken ct)
    {
        var response = await docker.Containers.WaitContainerAsync(handle.ContainerId, ct);
        return new SandboxExit(response.StatusCode);
    }

    public async Task RemoveAsync(SandboxHandle handle, CancellationToken ct)
    {
        try
        {
            await docker.Containers.RemoveContainerAsync(
                handle.ContainerId,
                new ContainerRemoveParameters { Force = true },
                ct);
        }
        catch (DockerContainerNotFoundException)
        {
        }
    }

    private static OutputStream ToStream(MultiplexedStream.TargetStream target) =>
        target == MultiplexedStream.TargetStream.StandardError ? OutputStream.StdErr : OutputStream.StdOut;
}
