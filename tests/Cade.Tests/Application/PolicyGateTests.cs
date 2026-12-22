using Cade.Application.Policy;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Tasks;
using Cade.Tests.Support;
using static Cade.Tests.Support.LadderSamples;

namespace Cade.Tests.Application;

public sealed class PolicyGateTests
{
    private static readonly ProjectPolicy Claushh = new(
        [
            Rule(NeverAloneCategory.WorkflowsOrCi, ".github/**"),
            Rule(NeverAloneCategory.Dependencies, "**/*.csproj", "global.json"),
            Rule(NeverAloneCategory.Migrations, "src/Data/Migrations/**"),
            Rule(NeverAloneCategory.AuthOrSecrets, "src/Auth/**"),
            Rule(NeverAloneCategory.DeletedFilesOrPublicApi, "src/**/*Endpoints.cs"),
            Rule(NeverAloneCategory.Harness, "CLAUDE.md"),
        ],
        [
            new RoutineCategory("docs", [PathGlob.Parse("docs/**"), PathGlob.Parse("*.md")], [], [], null),
            new RoutineCategory("tests", [PathGlob.Parse("tests/**")], [], [], null),
        ],
        "code",
        [],
        SelfStartGate.Default);

    private static readonly VerificationReport Passed = new(
        null, [new RungResult("Verification", RungStatus.Passed, "ok", null, [])]);

    private static NeverAloneRule Rule(string category, params string[] patterns) =>
        new(category, [.. patterns.Select(PathGlob.Parse)]);

    private static GateResult Evaluate(
        ProjectPolicy? policy = null, TaskSpec? task = null, string[]? labels = null, VerificationReport? report = null,
        PathGlob[]? ignored = null, params FileChange[] changes) =>
        PolicyGate.Evaluate(
            task ?? SampleRun.Task(), labels ?? [], new ChangeSet(changes), new ChangeSet(changes), report ?? Passed,
            policy ?? Claushh, ignored ?? []);

    private static GateResult Evaluate(params FileChange[] changes) => Evaluate(null, null, null, null, null, changes);

    [Fact]
    public void Change_without_a_rule_gets_the_default_category()
    {
        var gate = Evaluate(Change("src/Rooms/RoomService.cs"));

        Assert.Equal("code", gate.Category);
        Assert.True(gate.IsRoutine);
        Assert.Empty(gate.Fired);
        Assert.False(gate.HoldsWorkflows);
    }

    [Fact]
    public void Routine_category_needs_every_condition()
    {
        Assert.Equal("code", Evaluate(Change("docs/x.md"), Change("src/a.cs")).Category);
        Assert.Equal("docs", Evaluate(Change("docs/x.md")).Category);
        Assert.Equal("docs", Evaluate(Change("README.md"), Change("docs/x.md")).Category);

        var choreOnly = new ProjectPolicy(
            [], [new RoutineCategory("chores", [], [TaskKind.Chore], [], null)], "code", [], SelfStartGate.Default);
        var fix = SampleRun.Task() with { Kind = TaskKind.Fix };
        Assert.Equal("code", Evaluate(choreOnly, fix, null, null, null, Change("src/a.cs")).Category);
        Assert.Equal("chores", Evaluate(choreOnly, SampleRun.Task(), null, null, null, Change("src/a.cs")).Category);

        var labelled = new ProjectPolicy(
            [], [new RoutineCategory("tidy", [], [], ["tidy", "cleanup"], null)], "code", [], SelfStartGate.Default);
        Assert.Equal("code", Evaluate(labelled, null, ["other"], null, null, Change("src/a.cs")).Category);
        Assert.Equal("tidy", Evaluate(labelled, null, ["cleanup"], null, null, Change("src/a.cs")).Category);
    }

    [Fact]
    public void Routine_max_lines_leave_out_ignored_paths()
    {
        var policy = new ProjectPolicy([], [new RoutineCategory("small", [], [], [], 5)], "code", [], SelfStartGate.Default);
        var small = Change("src/a.cs", added: ["1", "2", "3"], removed: ["x", "y"]);
        var lockFile = Change("package-lock.json", added: [.. Enumerable.Repeat("l", 100)]);
        var binary = Change("logo.png", binary: true, added: [.. Enumerable.Repeat("b", 100)]);
        PathGlob[] ignored = [PathGlob.Parse("package-lock.json")];

        Assert.Equal("small", Evaluate(policy, null, null, null, ignored, small, lockFile, binary).Category);
        Assert.Equal("code", Evaluate(policy, null, null, null, null, small, lockFile).Category);
        Assert.Equal(
            "code",
            Evaluate(policy, null, null, null, ignored, Change("src/b.cs", added: ["1", "2", "3", "4", "5", "6"])).Category);
    }

    [Fact]
    public void Never_alone_rule_wins_over_routine()
    {
        var gate = Evaluate(Change("docs/x.md"), Change("src/Auth/Login.cs"));

        Assert.Equal(NeverAloneCategory.AuthOrSecrets, gate.Category);
        Assert.False(gate.IsRoutine);
    }

    [Fact]
    public void Never_alone_rule_sees_a_path_that_the_size_rung_ignores()
    {
        var gate = Evaluate(
            null, null, null, null, [PathGlob.Parse("src/Data/Migrations/**")],
            Change("src/Data/Migrations/001.cs", ChangeKind.Added));

        Assert.Equal(NeverAloneCategory.Migrations, gate.Category);
    }

    [Fact]
    public void Category_follows_the_design_order()
    {
        var gate = Evaluate(Change("src/Data/Migrations/001.cs"), Change("App/App.csproj"));

        Assert.Equal(NeverAloneCategory.Dependencies, gate.Category);
        Assert.Equal(
            [NeverAloneCategory.Dependencies, NeverAloneCategory.Migrations], gate.Fired.Select(rule => rule.Category));
        Assert.Equal("paths match **/*.csproj, global.json: App/App.csproj", gate.Fired[0].Detail);
        Assert.Equal("paths match src/Data/Migrations/**: src/Data/Migrations/001.cs", gate.Fired[1].Detail);
    }

    [Fact]
    public void Workflow_change_is_held()
    {
        var gate = Evaluate(Change(".github/workflows/ci.yml", ChangeKind.Added), Change("src/a.cs"));

        Assert.True(gate.HoldsWorkflows);
        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.Equal([".github/workflows/ci.yml"], gate.HeldWorkflows.Select(change => change.Path));
        Assert.Equal("workflow files changed: .github/workflows/ci.yml", gate.Fired[0].Detail);
    }

    [Fact]
    public void Renamed_workflow_is_held()
    {
        var into = Change(".github/workflows/ci.yml", ChangeKind.Renamed, oldPath: "build/ci.yml");
        var outOf = Change("build/release.yml", ChangeKind.Renamed, oldPath: ".github/workflows/release.yml");

        var gate = Evaluate(into, outOf, Change("src/a.cs"));

        Assert.Equal([into, outOf], gate.HeldWorkflows);
        Assert.Equal("workflow files changed: .github/workflows/ci.yml, .github/workflows/release.yml", gate.Fired[0].Detail);
    }

    [Fact]
    public void Workflow_prefix_ignores_letter_case()
    {
        var gate = Evaluate(Change(".GitHub/Workflows/x.yml", ChangeKind.Added));

        Assert.True(gate.HoldsWorkflows);
        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
    }

    [Fact]
    public void Symlink_at_the_workflows_folder_is_held()
    {
        var gate = Evaluate(Change(".github/workflows", ChangeKind.Added));

        Assert.True(gate.HoldsWorkflows);
        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.Equal([".github/workflows"], gate.HeldWorkflows.Select(change => change.Path));
    }

    [Fact]
    public void Symlink_at_the_github_folder_is_held()
    {
        var gate = Evaluate(Change(".github", ChangeKind.Added));

        Assert.True(gate.HoldsWorkflows);
        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.Equal([".github"], gate.HeldWorkflows.Select(change => change.Path));
    }

    [Fact]
    public void Workflows_folder_path_ignores_letter_case()
    {
        var gate = Evaluate(Change(".GitHub/Workflows", ChangeKind.Added));

        Assert.True(gate.HoldsWorkflows);
    }

    [Fact]
    public void Rename_out_of_the_github_folder_is_held()
    {
        var gate = Evaluate(Change("docs/github", ChangeKind.Renamed, oldPath: ".github"));

        Assert.True(gate.HoldsWorkflows);
    }

    [Theory]
    [InlineData(".github")]
    [InlineData(".GITHUB")]
    [InlineData(".github/workflows")]
    [InlineData(".GITHUB/WORKFLOWS")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData(".GITHUB/WORKFLOWS/CI.YML")]
    public void Each_workflow_path_is_held(string path)
    {
        var added = Change(path, ChangeKind.Added);
        var renamedFrom = Change("docs/moved", ChangeKind.Renamed, oldPath: path);
        var noRules = new ProjectPolicy([], [], "code", [], SelfStartGate.Default);

        var gate = Evaluate(policy: noRules, changes: [added, renamedFrom, Change("src/a.cs")]);

        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.Equal([added, renamedFrom], gate.HeldWorkflows);
        Assert.Equal($"workflow files changed: {path}, {path}", Assert.Single(gate.Fired).Detail);
    }

    [Fact]
    public void Other_github_files_fire_without_a_hold()
    {
        var gate = Evaluate(Change(".github/dependabot.yml"));

        Assert.False(gate.HoldsWorkflows);
        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.Equal("paths match .github/**: .github/dependabot.yml", Assert.Single(gate.Fired).Detail);
    }

    [Fact]
    public void Deleted_file_needs_a_decision()
    {
        var gate = Evaluate(Change("src/Old.cs", ChangeKind.Deleted));

        Assert.Equal(NeverAloneCategory.DeletedFilesOrPublicApi, gate.Category);
        Assert.Equal("files deleted: src/Old.cs", Assert.Single(gate.Fired).Detail);
    }

    [Fact]
    public void Fired_integrity_rule_is_weakened_tests()
    {
        var report = new VerificationReport(
            null,
            [new RungResult(
                IntegrityRung.RungName, RungStatus.Recorded, "rules fired", null,
                ["deleted-test-file (tests/a.test)", "fewer-assertions (1 removed, 0 added)"])]);

        var gate = Evaluate(null, null, null, report, null, Change("src/a.cs"));

        Assert.Equal(NeverAloneCategory.WeakenedTests, gate.Category);
        Assert.Equal(
            [
                new FiredRule(NeverAloneCategory.WeakenedTests, "deleted-test-file (tests/a.test)"),
                new FiredRule(NeverAloneCategory.WeakenedTests, "fewer-assertions (1 removed, 0 added)"),
            ],
            gate.Fired);
    }

    [Fact]
    public void Spec_task_needs_a_decision()
    {
        var gate = Evaluate(null, SampleRun.Task() with { Kind = TaskKind.Spec }, null, null, null, Change("docs/x.md"));

        Assert.Equal(NeverAloneCategory.Specification, gate.Category);
        Assert.Equal("the task is a spec", Assert.Single(gate.Fired).Detail);
    }

    [Fact]
    public void Long_path_lists_are_cut()
    {
        var gate = Evaluate([.. Enumerable.Range(1, 7).Select(number => Change($"src/f{number}.cs", ChangeKind.Deleted))]);

        Assert.Equal(
            "files deleted: src/f1.cs, src/f2.cs, src/f3.cs, src/f4.cs, src/f5.cs and 2 more", Assert.Single(gate.Fired).Detail);
        Assert.Equal(ItemList.MaxShown, PolicyGate.MaxPathsShown);
    }

    [Fact]
    public void Workflow_of_the_owner_fires_the_category_but_holds_nothing_when_the_agent_did_not_touch_it()
    {
        var owner = Change(".github/workflows/ci.yml", ChangeKind.Added);
        var agent = Change("src/Rooms/RoomService.cs");

        var gate = PolicyGate.Evaluate(
            SampleRun.Task(), [], new ChangeSet([owner, agent]), new ChangeSet([agent]), Passed, Claushh, []);

        Assert.Equal(NeverAloneCategory.WorkflowsOrCi, gate.Category);
        Assert.False(gate.HoldsWorkflows);
        Assert.Empty(gate.HeldWorkflows);
    }

    [Fact]
    public void Workflow_of_the_agent_is_held_on_a_continuation()
    {
        var agent = Change(".github/workflows/ci.yml", ChangeKind.Added);

        var gate = PolicyGate.Evaluate(
            SampleRun.Task(), [], new ChangeSet([Change("src/a.cs"), agent]), new ChangeSet([agent]), Passed, Claushh, []);

        Assert.True(gate.HoldsWorkflows);
        Assert.Equal([agent.Path], gate.HeldWorkflows.Select(change => change.Path));
    }
}
