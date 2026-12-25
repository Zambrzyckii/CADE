using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox.Session;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileRunOutput(StreamWriter transcript, StreamWriter stderr) : IRunOutput
{
    public async ValueTask WriteAsync(OutputLine line)
    {
        var writer = line.Channel == OutputChannel.StdErr ? stderr : transcript;
        await writer.WriteLineAsync(line.Text);
    }

    public async ValueTask DisposeAsync()
    {
        await transcript.DisposeAsync();
        await stderr.DisposeAsync();
    }
}
