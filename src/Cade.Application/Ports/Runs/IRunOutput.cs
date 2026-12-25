using Cade.Application.Sandbox;

namespace Cade.Application.Ports.Runs;

public interface IRunOutput : IAsyncDisposable
{
    ValueTask WriteAsync(OutputLine line);
}
