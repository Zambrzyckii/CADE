using Cade.Application.Night.Sweep;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Runs;

namespace Cade.Application.Ports.Runs;

// Call a read only after the sandbox of the run is removed, because no process may write to the folder while it is read.
public interface IHandoffStore
{
    HandoffLocation Create(RunId run);

    string? Read(RunId run);

    string? ReadQuestion(RunId run);

    FindingsFile? ReadFindings(RunId run);
}
