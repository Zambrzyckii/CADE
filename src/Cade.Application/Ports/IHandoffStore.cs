using Cade.Application.Night;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IHandoffStore
{
    HandoffLocation Create(RunId run);

    // Call only after the sandbox of the run is removed. Read checks the entry and then opens it, which is safe
    // only while no process can write to the folder.
    string? Read(RunId run);

    // question.md in the run's handoff folder, trimmed, or null when it is missing, empty or not a regular file. A link
    // is never followed and logs a warning, as Read does. At most 4 KiB, then "\n[question cut at 4 KiB]". The same
    // rule holds as for Read, call it only after the sandbox of the run is removed.
    string? ReadQuestion(RunId run);

    // The findings of findings.jsonl in the run's handoff folder, or null when it is missing, empty or not a regular file.
    // A link is never followed and logs a warning, as Read does.
    // At most 64 KiB are read and a line that the limit cuts is dropped, which Cut reports.
    // At most 50 lines that are not blank are read, and the lines past them are one problem.
    // The same rule holds as for Read, call it only after the sandbox of the run is removed.
    FindingsFile? ReadFindings(RunId run);
}
