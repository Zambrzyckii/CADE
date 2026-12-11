using System.Globalization;
using Apss.Worker.Tasks;

namespace Apss.Worker.Runs;

public static class PullRequestBody
{
    private const string NotReported = "not reported";

    public static string Build(TaskFile task, RunRecord record)
    {
        var rows = new (string Field, string Value)[]
        {
            ("Run", record.RunId),
            ("Base commit", record.BaseCommit),
            ("APSS commit", record.RepoCommit + (record.RepoDirty ? " (dirty)" : "")),
            ("Harness tree", record.HarnessTree + (record.HarnessDirty ? " (dirty)" : "")),
            ("Claude Code", record.ClaudeVersion),
            ("Model", record.Model),
            ("Image", record.ImageId),
            ("Turns", record.NumTurns?.ToString(CultureInfo.InvariantCulture) ?? NotReported),
            ("Cost (USD, estimate)", record.TotalCostUsd?.ToString(CultureInfo.InvariantCulture) ?? NotReported),
        };

        var lines = new List<string>
        {
            task.Body.TrimEnd(),
            "",
            "---",
            "",
            "| Field | Value |",
            "|---|---|",
        };
        lines.AddRange(rows.Select(r => $"| {r.Field} | {r.Value} |"));
        return string.Join('\n', lines) + "\n";
    }
}
