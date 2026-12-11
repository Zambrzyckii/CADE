using System.Globalization;
using Cade.Domain.Tasks;

namespace Cade.Worker.Runs;

public static class PullRequestBody
{
    private const string NotReported = "not reported";

    public static string Build(TaskSpec task, RunRecord record)
    {
        var rows = new (string Field, string Value)[]
        {
            ("Run", record.RunId),
            ("Base commit", record.BaseCommit),
            ("CADE commit", record.RepoCommit + (record.RepoDirty ? " (dirty)" : "")),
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
