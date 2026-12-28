using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed class RunDirectoryLayout(string runsRoot)
{
    public const string TranscriptFile = "transcript.jsonl";
    public const string StderrFile = "stderr.log";
    public const string RecordFile = "record.json";

    public const string HandoffFolder = "handoff";
    public const string DocumentFolder = "document";

    public string DirectoryFor(RunId run) => Path.Combine(runsRoot, run.Value);

    public string Ensure(RunId run)
    {
        var directory = DirectoryFor(run);
        Directory.CreateDirectory(directory);
        return directory;
    }

    public string HandoffDirectory(RunId run) => Path.Combine(DirectoryFor(run), HandoffFolder);

    public string DocumentDirectory(RunId run) => Path.Combine(DirectoryFor(run), DocumentFolder);
}
