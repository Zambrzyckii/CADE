using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;

namespace Cade.Tests.Support.Sandbox;

// The runs that neither change code nor review it, told apart and played as fake-claude.sh does.
internal static partial class ScriptedRoles
{
    public const string Plan = "plan";
    public const string Sweep = "sweep";
    public const string SweepOutOfTurns = "sweep-out-of-turns";
    public const string Triage = "triage";

    private const string OutOfTurns =
        """{"type":"result","subtype":"error_max_turns","is_error":true,"num_turns":40,"session_id":"s-fake"}""";

    public static string? ScenarioFor(SandboxSpec spec) => KindOf(spec) is Plan or Sweep or Triage ? KindOf(spec) : null;

    public static string? KindOf(SandboxSpec spec) =>
        spec.Command.Environment.GetValueOrDefault(SandboxLayout.RunKindVariable);

    public static void WriteFindings(SandboxSpec spec)
    {
        var handoff = spec.Handoff ?? throw new InvalidOperationException($"The sweep {spec.Name} has no handoff.");
        File.Copy(ScriptedSandboxRuntime.FakeClaudeFile("sweep-findings.jsonl"), Path.Combine(handoff.Value, "findings.jsonl"));
    }

    public static IReadOnlyList<string> SweepOutOfTurnsLines() => [SuccessLines()[0], OutOfTurns];

    // Files the first finding of the prompt and rejects the others.
    public static IReadOnlyList<string> TriageLines(string prompt)
    {
        var ids = FindingHeading().Matches(prompt)
            .Select(match => long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();
        var lines = SuccessLines();
        var result = JsonNode.Parse(lines[^1])!.AsObject();
        result["structured_output"] = new JsonObject
        {
            ["verdicts"] = new JsonArray([Filed(ids[0]), .. ids.Skip(1).Select(Rejected)]),
        };
        return [lines[0], result.ToJsonString()];
    }

    [GeneratedRegex(@"^### Finding (\d+)\r?$", RegexOptions.Multiline)]
    private static partial Regex FindingHeading();

    private static string[] SuccessLines() => File.ReadAllLines(ScriptedSandboxRuntime.FakeClaudeFile("success.jsonl"));

    private static JsonObject Filed(long finding) => new()
    {
        ["finding_id"] = finding,
        ["verdict"] = "file",
        ["reason"] = "fake filing",
        ["issue"] = new JsonObject
        {
            ["title"] = "Fix the readme command",
            ["goal"] = "Name a project that exists in the run command of the readme.",
            ["acceptance_criteria"] = "- The command in README.md starts the console project.",
            ["kind"] = "chore",
        },
    };

    private static JsonObject Rejected(long finding) =>
        new() { ["finding_id"] = finding, ["verdict"] = "reject", ["reason"] = "fake rejection" };
}
