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

    /// <summary>
    /// The trimmed text of question.md in the handoff folder of the run, or null when it is missing, empty or not a regular file.
    /// A link is never followed and logs a warning.
    /// A text above 4 KiB is cut there and ends with a line that says so.
    /// Call only after the sandbox of the run is removed.
    /// </summary>
    string? ReadQuestion(RunId run);

    /// <summary>
    /// The findings of findings.jsonl in the handoff folder of the run, or null when it is missing, empty or not a regular file.
    /// A link is never followed and logs a warning.
    /// At most 64 KiB are read and a line that the limit cuts is dropped, which Cut reports.
    /// At most 50 lines that are not blank are read, and the lines past them are one problem.
    /// Call only after the sandbox of the run is removed.
    /// </summary>
    FindingsFile? ReadFindings(RunId run);
}
