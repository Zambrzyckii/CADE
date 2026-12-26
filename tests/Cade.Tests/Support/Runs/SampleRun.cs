using Cade.Application.Agents;
using Cade.Application.Queue.Leases;
using Cade.Application.Runs;
using Cade.Application.Runs.Events;
using Cade.Application.Runs.Kinds.Fix;
using Cade.Application.Runs.Kinds.Implement;
using Cade.Application.Runs.Kinds.Review;
using Cade.Application.Runs.Preparation;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Diff;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Support.Runs;

internal static class SampleRun
{
    public const string BaseCommit = "b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1b1";

    public const string TaskTemplate = "{{repo}} {{branch}} {{project_instructions}} {{size_limit}} {{task}}";

    public const string FixTemplate = TaskTemplate + " FIX {{failure}} HANDOFF {{handoff}}";

    public const string ContinueTemplate = TaskTemplate + " CONTINUE {{request}} QUESTION {{question}}";

    public const string ReviewTemplate =
        "REVIEW {{review_skill}} SIZE {{size_limit}} TASK {{task}} HANDOFF {{handoff}} DIFF {{diff}}";

    public const string ReviewSkill = "Sample review rules.\n";

    public const string PlanTemplate =
        "PLAN {{repo}} {{project_instructions}} SKILL {{plan_skill}} SIZE {{size_limit}} TASK {{task}} FEEDBACK {{feedback}}";

    public const string PlanSkill = "Sample plan rules.\n";

    public const string SweepTemplate = "{{repo}} {{project_instructions}} {{sweep_skill}} {{night}} {{weekday}}";

    /// <summary>The findings start a line, because the fake Claude reads their ids from whole heading lines.</summary>
    public const string TriageTemplate =
        "{{repo}} {{project_instructions}} {{size_limit}} {{night}}\n{{findings}}\n{{context}}\n{{open_issues}}";

    public const string VerifiersJson = """
        {
          "verifiers": [ { "name": "ok", "run": "true", "timeoutSeconds": 60 } ],
          "testFiles": ["tests/**"],
          "sizeLimit": { "productionFiles": 6, "productionLines": 200, "testFiles": 6, "testLines": 400 },
          "integrity": { "testCaseMarkers": ["[Fact"], "skipMarkers": ["Skip ="], "assertionMarkers": ["Assert."], "configFiles": [] }
        }
        """;

    public const string VerifiersJsonWithPackageLock = """
        {
          "verifiers": [ { "name": "ok", "run": "true", "timeoutSeconds": 60 } ],
          "testFiles": ["tests/**"],
          "sizeLimit": { "productionFiles": 6, "productionLines": 200, "testFiles": 6, "testLines": 400, "ignored": ["web/package-lock.json"] },
          "integrity": { "testCaseMarkers": ["[Fact"], "skipMarkers": ["Skip ="], "assertionMarkers": ["Assert."], "configFiles": [] },
          "review": { "packageLocks": ["web/package-lock.json"] }
        }
        """;

    public const string VerifiersJsonWithMigrationsAndPackageLock = """
        {
          "verifiers": [ { "name": "ok", "run": "true", "timeoutSeconds": 60 } ],
          "testFiles": ["tests/**"],
          "sizeLimit": { "productionFiles": 6, "productionLines": 200, "testFiles": 6, "testLines": 400, "ignored": ["web/package-lock.json", "src/Data/Migrations/**"] },
          "integrity": { "testCaseMarkers": ["[Fact"], "skipMarkers": ["Skip ="], "assertionMarkers": ["Assert."], "configFiles": [] },
          "review": { "shownInFull": ["src/Data/Migrations/**"], "packageLocks": ["web/package-lock.json"] }
        }
        """;

    public static RunIdentity Identity() => new(
        RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero)),
        TaskId.Parse("t1"),
        RepositoryId.Parse("acme/widgets"),
        BranchName.Parse("main"),
        CommitId.Parse(BaseCommit),
        RunKind.Implement);

    public static RunProvenance Provenance() => new(
        new HarnessVersion(
            new TreeVersion(CommitId.Parse("a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1"), WorkingTreeState.Dirty),
            new TreeVersion(CommitId.Parse("e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1"), WorkingTreeState.Clean)),
        "sha256:abc",
        "docker",
        new AgentVersion("Claude Code", "2.1.340"),
        "claude-sonnet-5-5");

    public static AgentTelemetry Agent() => new(
        new SessionStarted("s1", "claude-sonnet-5-5", "2.1.340"),
        new SessionFinished("s1", "success", false, 7, 0.12m, 95000, null),
        5,
        0,
        Termination.Exited);

    public static RunResult Result(RunOutcome outcome = RunOutcome.Committed, params string[] errors) => new(
        outcome,
        errors,
        new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero),
        TimeSpan.FromSeconds(95));

    public static RunRecord Record(RunOutcome outcome = RunOutcome.Committed, params string[] errors) =>
        new(Identity(), Provenance(), Agent(), Result(outcome, errors));

    public static RunReport Report(RunOutcome outcome, AgentTelemetry? agent, bool recordSaved = true, params string[] errors) =>
        new(
            Outcome: outcome,
            Record: Record(outcome, errors) with { Telemetry = agent },
            Save: recordSaved ? new SaveResult.Saved("/tmp/cade-sample/record.json") : new SaveResult.NotSaved(errors[^1]),
            Workspace: null,
            Commit: null,
            ArchiveResult: null);

    public static TaskSpec Task() => TaskSpec.Parse(
        TaskId.Parse("t1"),
        "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n", "sample");

    public static Workspace Workspace() => new(
        WorkspaceLocation.Parse("/tmp/cade-sample-workspace"), AgentBranch.Parse("agent/t1"), CommitId.Parse(BaseCommit));

    public static Run NewRun() => Run.Start(
        RunKind.Implement, Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"),
        new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    public static Lease Lease() => new(new TaskKey(1), 1, "test");

    public static RunEventPublisher Events() =>
        new(new NoRunEvents(), NewRun().Id, text => text, TimeProvider.System, NullLogger.Instance);

    public static RunRequest Request(RunKind kind = RunKind.Implement)
    {
        var (repository, main) = (RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"));
        var commit = CommitId.Parse(BaseCommit);
        return kind switch
        {
            RunKind.Implement => new ImplementRequest(Task(), repository, main, Lease()),
            RunKind.Fix => new FixRequest(
                Spec: Task(),
                Repository: repository,
                BaseBranch: main,
                Lease: Lease(),
                Fix: new FixInput(Source: Workspace(), Commit: commit, Failure: "the build failed", Handoff: null),
                Round: 1),
            RunKind.Review => new ReviewRequest(
                Spec: Task(),
                Repository: repository,
                BaseBranch: main,
                Lease: Lease(),
                Review: new ReviewInput(Commit: commit, Diff: "the diff", Handoff: null),
                Round: 1),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
        };
    }

    public static PreparedRun Prepared(string image = TestImages.Sandbox) => new(
        new SecretSet([]),
        "Sample prompt.",
        Provenance().HarnessVersion,
        HarnessLocation.Parse("/tmp/cade-sample-harness"),
        new SandboxImage(ImageReference.Parse(image), "sha256:abc"),
        new CommitAuthor("Owner", "owner@example.invalid"),
        Verification(),
        []);

    public static AgentProfile Profile() => new("claude-sonnet-5-5", "high", 30, 2m, TimeSpan.FromSeconds(60), null);

    public static VerificationRules Verification() => new(
        "widgets",
        [new CheckCommand("ok", "true", 60)],
        [],
        [PathGlob.Parse("tests/**")],
        new SizeLimit(6, 200, 6, 400, []),
        new IntegrityRules(["[Fact"], ["Skip ="], ["Assert."], []),
        null,
        ReviewDiffRules.None);
}
