using System.Runtime.CompilerServices;
using System.Text;
using Cade.Application.Sandbox.Session;
using Docker.DotNet;

namespace Cade.Adapters.Docker;

internal static class DockerOutputReader
{
    public static async IAsyncEnumerable<OutputLine> ReadAsync(
        MultiplexedStream stream,
        [EnumeratorCancellation] CancellationToken ct)
    {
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
                    yield return new OutputLine(ToChannel(read.Target), text.ToString());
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
                yield return new OutputLine(ToChannel(target), text.ToString());
            }
        }
    }

    private static OutputChannel ToChannel(MultiplexedStream.TargetStream target) =>
        target == MultiplexedStream.TargetStream.StandardError ? OutputChannel.StdErr : OutputChannel.StdOut;
}
