using Cade.Application.Sandbox;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IHandoffStore
{
    HandoffLocation Create(RunId run);

    string? Read(RunId run);
}
