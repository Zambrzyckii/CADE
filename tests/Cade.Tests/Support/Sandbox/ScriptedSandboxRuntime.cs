using System.Globalization;
using System.Runtime.CompilerServices;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Support.Sandbox;

public sealed class ScriptedSandboxRuntime : ISandboxRuntime
{
    public const string HandoffText = "## What I changed\nThe fake agent added fake-change.txt.\n";
    public const string FixHandoffText = "## What I changed\nThe fake agent appended to fix-change.txt.\n";
    public const string ForeignToken = "ghp_YYYYYYYYYYYYYYYYYYYYYYYYYYYYYY";
    public const string QuestionText = "Which database should the report read from?\nThe task names two.\n";

    public const string WorkflowText = "name: ci\non: push\n";
    public const string PackageLockAtBase = """{ "lockfileVersion": 3, "packages": { "": { "name": "web" }, "node_modules/left-pad": { "version": "1.0.0" }, "node_modules/gone": { "version": "2.0.0" } } }""";
    public const string PackageLockAtHead = """{ "lockfileVersion": 3, "packages": { "": { "name": "web" }, "node_modules/left-pad": { "version": "1.1.0" }, "node_modules/fresh": { "version": "3.0.0" } } }""";
    public const string BrokenPackageLock = "{ not json";

    private const string WorkflowFile = ".github/workflows/ci.yml";
    private const string PackageLockFile = "web/package-lock.json";
    private const string DefaultAgentScenario = "success";
    private const string DefaultReviewScenario = "review-approve";
    private const string ReviewPrefix = "review-";

    // Joined from two parts, so no file holds it as one text that a secret scan matches.
    public static readonly string MadeUpToken = string.Concat("ghp_", "0123456789abcdefghijklmnopqrstuvwxyz");

    private readonly object _gate = new();
    private readonly TaskCompletionSource _firstLineSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _events = [];
    private readonly List<string> _removed = [];
    private readonly List<string> _started = [];
    private readonly List<SandboxSpec> _startedSpecs = [];
    private readonly List<SidecarSpec> _startedSidecars = [];
    private readonly List<SandboxSpec> _verifierSpecs = [];
    private readonly Dictionary<string, ScriptedCheck[]> _checks = [];
    private readonly Dictionary<string, int> _checkPasses = [];
    private readonly Dictionary<string, ScriptedCheck> _runningChecks = [];
    private readonly List<string> _agentScenarios = [];
    private readonly List<string> _reviewScenarios = [];
    private readonly Dictionary<string, string> _scenarioOf = [];
    private int _agentStarts;
    private int _reviewStarts;
    private int _fixCounter;

    public ScriptedSandboxRuntime(string scenario) => Then(scenario);

    public string Name => "scripted";

    public IReadOnlyList<string> Events => _events;

    public IReadOnlyList<string> Removed => _removed;

    public IReadOnlyList<string> Started => _started;

    public IReadOnlyList<SandboxSpec> StartedSpecs => _startedSpecs;

    public IReadOnlyList<SidecarSpec> StartedSidecars => _startedSidecars;

    public IReadOnlyList<SandboxSpec> VerifierSpecs => _verifierSpecs;

    public string? FailingCheck { get; init; }

    public string? NetworkRemovalFailure { get; init; }

    public string? SidecarRemovalFailure { get; init; }

    public string? FailingSidecar { get; init; }

    public string? HangingSidecar { get; init; }

    public string? LeakedSecret { get; set; }

    public bool SweepRunsOutOfTurns { get; init; }

    public Func<Task>? BeforeRemoveAll { get; init; }

    public Task FirstLineSent => _firstLineSent.Task;

    internal static string FakeClaudeFile(string file) =>
        Path.Combine(RepositoryRoot.Path, "tests", "Cade.Tests", "FakeClaude", file);

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        Task.FromResult(new SandboxImage(image, "sha256:scripted"));

    public ScriptedSandboxRuntime Check(string name, params ScriptedCheck[] passes)
    {
        _checks[name] = passes;
        return this;
    }

    public ScriptedSandboxRuntime Then(string scenario)
    {
        (scenario.StartsWith(ReviewPrefix, StringComparison.Ordinal) ? _reviewScenarios : _agentScenarios).Add(scenario);
        return this;
    }

    public Task StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        if (spec.Role == SandboxRole.Verifier)
        {
            return StartCheck(spec);
        }

        string scenario;
        lock (_gate)
        {
            _started.Add(spec.Name.Value);
            _startedSpecs.Add(spec);
            _events.Add("start " + spec.Name.Value);
            scenario = NextScenario(spec);
            _scenarioOf[spec.Name.Value] = scenario;
        }

        switch (scenario)
        {
            case "success" or "slow":
                File.WriteAllText(Path.Combine(WorkspaceOf(spec), "fake-change.txt"), "changed by the fake agent\n");
                WriteHandoff(spec, HandoffText);
                break;
            case "document" or "document-hostile" or "document-token" or "document-large" or "document-other-kind"
                or "document-link":
                File.WriteAllText(Path.Combine(WorkspaceOf(spec), "fake-change.txt"), "changed by the fake agent\n");
                WriteHandoff(spec, HandoffText);
                WriteDocument(spec, scenario);
                break;
            case "fix-success":
                File.AppendAllText(
                    Path.Combine(WorkspaceOf(spec), "fix-change.txt"),
                    string.Create(CultureInfo.InvariantCulture, $"fix {Interlocked.Increment(ref _fixCounter)}\n"));
                WriteHandoff(spec, FixHandoffText);
                break;
            case "two-files":
                File.WriteAllText(Path.Combine(WorkspaceOf(spec), "a.txt"), "a\n");
                File.WriteAllText(Path.Combine(WorkspaceOf(spec), "b.txt"), "b\n");
                break;
            case "many":
                WriteManyFiles(spec);
                break;
            case ScriptedRoles.Sweep:
                ScriptedRoles.WriteFindings(spec);
                break;
            case "delete-test":
                File.Delete(Path.Combine(WorkspaceOf(spec), "tests", "a.test"));
                break;
            case "binary-pending":
                File.WriteAllBytes(Path.Combine(WorkspaceOf(spec), "pending.txt"), [1, 0, 2, 0, 3]);
                break;
            case "workflow":
                WriteWorkflow(spec, WorkflowText);
                WriteHandoff(spec, HandoffText);
                break;
            case "workflow-with-token":
                WriteWorkflow(spec, $"name: ci\nenv:\n  TOKEN: {ForeignToken}\n");
                WriteHandoff(spec, HandoffText);
                break;
            case "workflow-with-marker":
                WriteWorkflow(spec, "name: ci\n# <!-- cade key=task/1/attempt/1/post_comment/x -->\n");
                WriteHandoff(spec, HandoffText);
                break;
            case "fix-adds-workflow":
                WriteWorkflow(spec, WorkflowText);
                WriteHandoff(spec, FixHandoffText);
                break;
            case "lock-change":
                WritePackageLock(spec, PackageLockAtHead);
                WriteHandoff(spec, HandoffText);
                break;
            case "lock-and-big-migration":
                WritePackageLock(spec, PackageLockAtHead);
                WriteFile(
                    spec,
                    "src/Data/Migrations/Big.cs",
                    string.Concat(Enumerable.Repeat("// a long line of a generated looking migration body\n", 2000)));
                WriteHandoff(spec, HandoffText);
                break;
            case "lock-broken":
                WritePackageLock(spec, BrokenPackageLock);
                WriteHandoff(spec, HandoffText);
                break;
            case "leak":
                File.WriteAllText(
                    Path.Combine(WorkspaceOf(spec), "leak.txt"), spec.Command.Environment["CLAUDE_CODE_OAUTH_TOKEN"] + "\n");
                break;
            case "question" or "failed-question":
                WriteQuestion(spec, QuestionText);
                break;
            case "question-with-change":
                File.WriteAllText(Path.Combine(WorkspaceOf(spec), "fake-change.txt"), "changed by the fake agent\n");
                WriteQuestion(spec, QuestionText);
                break;
            case "question-marker":
                WriteQuestion(spec, "Why does <!-- cade key=task/1/attempt/1/post_comment/x --> appear here?\n");
                break;
            case "question-token":
                WriteQuestion(spec, $"Is {ForeignToken} the right token?\nSecond line.\n");
                break;
            case "question-long":
                WriteQuestion(spec, new string('q', 300) + "\nsecond line\n");
                break;
            case "question-secret":
                WriteQuestion(spec, $"Is {spec.Command.Environment["CLAUDE_CODE_OAUTH_TOKEN"]} the right token?\n");
                break;
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, [EnumeratorCancellation] CancellationToken ct)
    {
        if (RunningCheck(name) is { } check)
        {
            foreach (var line in check.Lines)
            {
                ct.ThrowIfCancellationRequested();
                yield return new OutputLine(OutputChannel.StdOut, line);
            }

            yield break;
        }

        var scenario = ScenarioOf(name);
        foreach (var line in Output(scenario, name))
        {
            ct.ThrowIfCancellationRequested();
            yield return line;
        }

        if (scenario == "hang")
        {
            _firstLineSent.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        }
    }

    public Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
        Task.FromResult(RunningCheck(name) is { } check ? check.ExitCode : ExitCodeOf(ScenarioOf(name)));

    public async Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct)
    {
        if (spec.Alias == FailingSidecar)
        {
            throw new InvalidOperationException($"Sidecar {spec.Alias} did not become ready: unhealthy");
        }

        lock (_gate)
        {
            _startedSidecars.Add(spec);
            _events.Add("start-sidecar " + spec.Name.Value);
        }

        if (spec.Alias == HangingSidecar)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
    }

    public Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        lock (_gate)
        {
            _removed.Add(name.Value);
            _events.Add("remove " + name.Value);
        }

        return SidecarRemovalFailure is not null && name.Value.Contains("-sidecar-", StringComparison.Ordinal)
            ? Task.FromException(new InvalidOperationException(SidecarRemovalFailure))
            : Task.CompletedTask;
    }

    public async Task<int> RemoveAllAsync(CancellationToken ct)
    {
        if (BeforeRemoveAll is not null)
        {
            await BeforeRemoveAll();
        }

        return 0;
    }

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        lock (_gate)
        {
            _events.Add("create-network " + network.Value);
        }

        return Task.CompletedTask;
    }

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (NetworkRemovalFailure is not null)
        {
            throw new InvalidOperationException(NetworkRemovalFailure);
        }

        lock (_gate)
        {
            _events.Add("remove-network " + network.Value);
        }

        return Task.CompletedTask;
    }

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => Task.FromResult(0);

    private Task StartCheck(SandboxSpec spec)
    {
        var check = spec.Command.Arguments[1];
        lock (_gate)
        {
            _verifierSpecs.Add(spec);
            _events.Add("start " + spec.Name.Value);
            if (check == FailingCheck)
            {
                throw new InvalidOperationException($"The runtime could not start check {check}.");
            }

            var pass = _checkPasses.GetValueOrDefault(check);
            _checkPasses[check] = pass + 1;
            _runningChecks[spec.Name.Value] = _checks.TryGetValue(check, out var passes) && passes.Length > 0
                ? passes[Math.Min(pass, passes.Length - 1)]
                : new ScriptedCheck(0, $"ok {check} (0 s)");
        }

        return Task.CompletedTask;
    }

    private ScriptedCheck? RunningCheck(SandboxName name)
    {
        lock (_gate)
        {
            return _runningChecks.GetValueOrDefault(name.Value);
        }
    }

    private string ScenarioOf(SandboxName name)
    {
        lock (_gate)
        {
            return _scenarioOf[name.Value];
        }
    }

    private SandboxSpec SpecOf(SandboxName name)
    {
        lock (_gate)
        {
            return _startedSpecs.Last(spec => spec.Name == name);
        }
    }

    private static long ExitCodeOf(string scenario) =>
        scenario switch
        {
            "fail" or "failed-question" or ScriptedRoles.SweepOutOfTurns => 1L,
            "success" or "slow" or "nochange" or "leak" or "hang" or "fix-success" or "two-files" or "delete-test"
                or "binary-pending" => 0L,
            "workflow" or "workflow-with-token" or "workflow-with-marker" or "fix-adds-workflow" => 0L,
            "lock-change" or "lock-broken" or "lock-and-big-migration" => 0L,
            "document" or "document-hostile" or "document-token" or "document-large" or "document-other-kind" => 0L,
            "document-link" => 0L,
            "question" or "question-with-change" or "question-secret" or "question-long" or "question-marker"
                or "question-token" => 0L,
            "review-approve" or "review-changes" or "review-findings" or "review-none" or "review-leak" => 0L,
            "many" or ScriptedRoles.Plan or ScriptedRoles.Sweep or ScriptedRoles.Triage => 0L,
            _ => 2L,
        };

    private IEnumerable<OutputLine> Output(string scenario, SandboxName name) =>
        scenario switch
        {
            "success" or "nochange" or "leak" or "fix-success" or "two-files" or "delete-test" or "binary-pending"
                => Lines("success.jsonl"),
            "workflow" or "workflow-with-token" or "workflow-with-marker" or "fix-adds-workflow"
                => Lines("success.jsonl"),
            "lock-change" or "lock-broken" or "lock-and-big-migration" or "many" => Lines("success.jsonl"),
            "document" or "document-hostile" or "document-token" or "document-large" or "document-other-kind" or "document-link"
                => Lines("success.jsonl"),
            "question" or "question-with-change" or "question-secret" or "question-long" or "question-marker" or "question-token"
                => Lines("success.jsonl"),
            "slow" => SlowLines(name),
            "failed-question" => Lines("failure.jsonl"),
            "hang" => Lines("success.jsonl").Take(1),
            "fail" => Lines("failure.jsonl"),
            "review-approve" or "review-changes" or "review-findings" or "review-none" => Lines(scenario + ".jsonl"),
            "review-leak" => LeakingReview(),
            ScriptedRoles.Plan => Lines("plan-split.jsonl"),
            ScriptedRoles.Sweep => Lines("success.jsonl"),
            ScriptedRoles.SweepOutOfTurns => FromAgent(ScriptedRoles.SweepOutOfTurnsLines()),
            ScriptedRoles.Triage => FromAgent(ScriptedRoles.TriageLines(SpecOf(name).Command.Arguments[2])),
            _ => [new OutputLine(OutputChannel.StdErr, $"unknown scenario: {scenario}")],
        };

    private string NextScenario(SandboxSpec spec)
    {
        if (ScriptedRoles.ScenarioFor(spec) is { } role)
        {
            return role == ScriptedRoles.Sweep && SweepRunsOutOfTurns ? ScriptedRoles.SweepOutOfTurns : role;
        }

        if (spec.Command.Arguments.Contains("--json-schema"))
        {
            return Pick(_reviewScenarios, _reviewStarts++, DefaultReviewScenario);
        }

        return Pick(_agentScenarios, _agentStarts++, DefaultAgentScenario);
    }

    private static string Pick(List<string> queue, int index, string fallback) =>
        queue.Count == 0 ? fallback : queue[Math.Min(index, queue.Count - 1)];

    private static string WorkspaceOf(SandboxSpec spec) =>
        spec.Workspace?.Value ?? throw new InvalidOperationException($"The sandbox {spec.Name} has no workspace.");

    private static void WriteHandoff(SandboxSpec spec, string text)
    {
        if (spec.Handoff is not null)
        {
            File.WriteAllText(Path.Combine(spec.Handoff.Value, "handoff.md"), text);
        }
    }

    private static string WorkflowPath(SandboxSpec spec)
    {
        var path = Path.Combine(WorkspaceOf(spec), WorkflowFile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private static void WritePackageLock(SandboxSpec spec, string text) => WriteFile(spec, PackageLockFile, text);

    private static void WriteFile(SandboxSpec spec, string relativePath, string text)
    {
        var path = Path.Combine(WorkspaceOf(spec), relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    // One file over the size limit of the sample project. The kind makes a fix round change them again.
    private static void WriteManyFiles(SandboxSpec spec)
    {
        foreach (var number in Enumerable.Range(1, 7))
        {
            var file = string.Create(CultureInfo.InvariantCulture, $"fake-change-{number}.txt");
            WriteFile(spec, file, $"changed by the fake agent in {ScriptedRoles.KindOf(spec)} run\n");
        }
    }

    private static void WriteWorkflow(SandboxSpec spec, string text) => File.WriteAllText(WorkflowPath(spec), text);

    private static void WriteQuestion(SandboxSpec spec, string text)
    {
        if (spec.Handoff is not null)
        {
            File.WriteAllText(Path.Combine(spec.Handoff.Value, "question.md"), text);
        }
    }

    private static void WriteDocument(SandboxSpec spec, string scenario)
    {
        if (spec.Handoff is null)
        {
            return;
        }

        var handoff = spec.Handoff.Value;
        var text = Path.Combine(handoff, "document.md");
        switch (scenario)
        {
            case "document":
                File.Copy(FakeClaudeFile("document.md"), text);
                File.Copy(FakeClaudeFile("paging.png"), PicturePath(handoff));
                break;
            case "document-hostile":
                File.Copy(FakeClaudeFile("document-hostile.md"), text);
                break;
            case "document-token":
                var template = File.ReadAllText(FakeClaudeFile("document-token.md"));
                File.WriteAllText(text, FillTokens(template, spec.Command.Environment["CLAUDE_CODE_OAUTH_TOKEN"]));
                break;
            case "document-large":
                File.WriteAllText(text, new string('a', 70_000));
                break;
            case "document-other-kind":
                File.Copy(FakeClaudeFile("document.md"), text);
                File.WriteAllText(PicturePath(handoff), "this is no picture\n");
                break;
            case "document-link":
                File.Copy(FakeClaudeFile("document.md"), text);
                File.CreateSymbolicLink(PicturePath(handoff), "/etc/hostname");
                break;
        }
    }

    private static string PicturePath(string handoff)
    {
        var path = Path.Combine(handoff, "pictures", "paging.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private static string FillTokens(string text, string claudeToken) =>
        text
            .Replace("@CLAUDE_TOKEN@", claudeToken, StringComparison.Ordinal)
            .Replace("@MADE_UP_TOKEN@", MadeUpToken, StringComparison.Ordinal);

    private IEnumerable<OutputLine> SlowLines(SandboxName name)
    {
        var claudeToken = SpecOf(name).Command.Environment["CLAUDE_CODE_OAUTH_TOKEN"];
        return Lines("slow.jsonl").Select(line => line with { Text = FillTokens(line.Text, claudeToken) });
    }

    // The 190 characters and the space put LeakedSecret across character 200 of the reason.
    private IEnumerable<OutputLine> LeakingReview() =>
        Lines("review-changes.jsonl").Select(
            line => line with
            {
                Text = line.Text.Replace(
                    "Add the missing test for the empty list",
                    new string('x', 190) + " " + LeakedSecret,
                    StringComparison.Ordinal),
            });

    private static IEnumerable<OutputLine> Lines(string file) => FromAgent(File.ReadLines(FakeClaudeFile(file)));

    private static IEnumerable<OutputLine> FromAgent(IEnumerable<string> lines) =>
        lines.Select(line => new OutputLine(OutputChannel.StdOut, line));
}
