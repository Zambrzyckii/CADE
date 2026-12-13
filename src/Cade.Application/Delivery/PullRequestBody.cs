using System.Globalization;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

public static class PullRequestBody
{
    private const string NotReported = "not reported";

    public static string Build(
        TaskSpec task, RunIdentity identity, RunProvenance provenance, AgentTelemetry agent, IReadOnlyList<StepNote> notes)
    {
        var rows = new (string Field, string Value)[]
        {
            ("Run", identity.Run.Value),
            ("Base commit", identity.BaseCommit?.Value ?? ""),
            ("CADE commit", WithState(provenance.Harness.Repository)),
            ("Harness tree", WithState(provenance.Harness.Harness)),
            ("Claude Code", provenance.Agent.Version),
            ("Model", provenance.Model),
            ("Image", provenance.ImageId),
            ("Runtime", provenance.Runtime),
            ("Turns", agent.Finished?.NumTurns.ToString(CultureInfo.InvariantCulture) ?? NotReported),
            ("Cost (USD, estimate)", agent.Finished?.TotalCostUsd?.ToString(CultureInfo.InvariantCulture) ?? NotReported),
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
        lines.AddRange(rows.Select(r => Row(r.Field, r.Value)));
        lines.AddRange(notes.Select(note => Row(note.Step, note.Result)));
        return string.Join('\n', lines) + "\n";
    }

    private static string Row(string field, string value) => $"| {Cell(field)} | {Cell(value)} |";

    private static string Cell(string text) => text.Replace("|", "\\|").Replace('\r', ' ').Replace('\n', ' ');

    private static string WithState(TreeVersion tree) =>
        tree.Sha + (tree.State == WorkingTreeState.Dirty ? " (dirty)" : "");
}
