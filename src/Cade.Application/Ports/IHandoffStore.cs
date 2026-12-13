using Cade.Application.Sandbox;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IHandoffStore
{
    HandoffLocation Create(RunId run);

    // Call only after the sandbox of the run is removed. Read checks the entry and then opens it, which is safe
    // only while no process can write to the folder.
    string? Read(RunId run);
}
