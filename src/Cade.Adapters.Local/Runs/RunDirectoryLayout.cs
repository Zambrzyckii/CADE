using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Runs;

internal sealed class RunDirectoryLayout(string runsRoot)
{
    public const string TranscriptFile = "transcript.jsonl";
    public const string StderrFile = "stderr.log";
    public const string RecordFile = "record.json";

    public string DirectoryFor(RunId run) => Path.Combine(runsRoot, run.Value);
}
