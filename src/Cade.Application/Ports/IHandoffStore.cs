using Cade.Application.Night;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IHandoffStore
{
    HandoffLocation Create(RunId run);

    /// <summary>
    /// Call only after the sandbox of the run is removed, because no process may write to the folder while it is read.
    /// </summary>
    string? Read(RunId run);

    /// <summary>Call only after the sandbox of the run is removed.</summary>
    string? ReadQuestion(RunId run);

    /// <summary>Call only after the sandbox of the run is removed.</summary>
    FindingsFile? ReadFindings(RunId run);
}
