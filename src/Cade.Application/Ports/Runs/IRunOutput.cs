using Cade.Application.Sandbox.Session;

namespace Cade.Application.Ports.Runs;

public interface IRunOutput : IAsyncDisposable
{
    ValueTask WriteAsync(OutputLine line);
}
