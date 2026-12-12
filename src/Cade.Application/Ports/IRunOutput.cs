using Cade.Application.Sandbox;

namespace Cade.Application.Ports;

public interface IRunOutput : IAsyncDisposable
{
    ValueTask WriteAsync(OutputLine line);
}
