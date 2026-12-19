using Cade.Application.Ports;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;
using Cade.Tests.Support;
using static Cade.Tests.Support.LadderSamples;

namespace Cade.Tests.Application;

public sealed class SpecificationGateRungTests
{
    private const string Pending = "tests/Scenarios/pending.txt";
    private const string Spec = "add-document-approval";
    private const string Header = "# Scenarios waiting for their implementation.\n";

    private static readonly VerificationRules Project = SampleRun.Verification() with
    {
        Specification = new SpecificationRules(
            [PathGlob.Parse("tests/Scenarios/**/*Scenarios.cs")], [PathGlob.Parse("tests/Scenarios/Driver/**")], Pending),
    };

    private readonly SpecificationGateRung _rung = new();

    private static TaskSpec Task(string id, TaskKind kind, params string[] dependsOn) => SampleRun.Task() with
    {
        Id = TaskId.Parse(id),
        Kind = kind,
        DependsOn = [.. dependsOn.Select(TaskId.Parse)],
    };

    private static string Lines(params string[] lines) => Header + string.Concat(lines.Select(line => line + "\n"));

    private RungResult Evaluate(
        TaskSpec task, string? atBase, string? atHead, VerificationRules? project = null, params FileChange[] changes) =>
        _rung.Evaluate(Evidence(
            project ?? Project, changes, task: task, pendingAtBase: Read(atBase), pendingAtHead: Read(atHead)));

    private static FileAtCommit Read(string? text) => text is null ? new FileAtCommit.Missing() : new FileAtCommit.Text(text);

    private static FileChange Scenarios(
        string path = "tests/Scenarios/DocumentScenarios.cs", ChangeKind kind = ChangeKind.Added, string[]? removed = null,
        string? oldPath = null) =>
        Change(path, kind, added: ["[Fact] public void A() {}"], removed: removed, oldPath: oldPath);

    private static FileChange DriverCode(ChangeKind kind = ChangeKind.Modified) => Change("tests/Scenarios/Driver/Skip.cs", kind);

    private static FileChange PendingFile() => Change(Pending);

    private static void AssertFailed(RungResult result, string summary)
    {
        Assert.Equal("Specification gate", result.Rung);
        Assert.Equal(RungStatus.Failed, result.Status);
        Assert.Equal(summary, result.Summary);
        Assert.Equal(summary, result.Details);
        Assert.Empty(result.Fired);
    }

    private static void AssertPassed(RungResult result, string summary)
    {
        Assert.Equal(RungStatus.Passed, result.Status);
        Assert.Equal(summary, result.Summary);
        Assert.Null(result.Details);
        Assert.Empty(result.Fired);
    }

    [Fact]
    public void Unconfigured_project_skips_the_gate()
    {
        var result = Evaluate(Task("t1", TaskKind.Feature), null, null, SampleRun.Verification(), Scenarios());

        Assert.Equal(RungStatus.Skipped, result.Status);
        Assert.Equal("not configured for this project", result.Summary);
        Assert.Null(result.Details);
        Assert.Empty(result.Fired);
    }

    [Fact]
    public void Invalid_pending_file_fails_the_gate()
    {
        var result = Evaluate(Task(Spec, TaskKind.Spec), null, Lines("t1  broken"), null, Scenarios(), PendingFile());

        AssertFailed(
            result, $"the pending scenarios file is invalid: {Pending} line 2 is invalid, the scenario name may hold only ASCII letters, digits, '_' and '.'.");
    }

    [Fact]
    public void Repeated_scenario_at_the_head_fails_the_gate_without_a_throw()
    {
        var head = Lines($"{Spec} Same_name", $"{Spec} Same_name");

        var result = Evaluate(Task(Spec, TaskKind.Spec), null, head, null, Scenarios(), PendingFile());

        AssertFailed(result, $"the pending scenarios file is invalid: {Pending} lists scenario 'Same_name' twice.");
    }

    [Fact]
    public void Broken_base_file_throws_even_when_the_head_is_the_same()
    {
        var broken = Lines("t1  broken");

        Assert.Throws<InvalidInputException>(
            () => Evaluate(Task("tidy-up", TaskKind.Chore), broken, broken, null, Change("src/Documents.cs")));
    }

    [Fact]
    public void Spec_with_scenarios_driver_and_own_pending_lines_passes()
    {
        var result = Evaluate(
            Task(Spec, TaskKind.Spec),
            Lines("older-spec Old_scenario"),
            Lines("older-spec Old_scenario", $"{Spec} Alice_adds_a_document", $"{Spec} Bob_rejects_a_document"),
            null,
            Scenarios(),
            DriverCode(),
            PendingFile());

        AssertPassed(result, "spec task, 2 pending scenarios added");
    }

    [Fact]
    public void Spec_changing_production_code_fails()
    {
        var result = Evaluate(
            Task(Spec, TaskKind.Spec), null, Lines($"{Spec} Alice_adds_a_document"), null,
            Scenarios(), PendingFile(), Change("src/Documents.cs"), Change("src/Other|file.cs"));

        AssertFailed(
            result, $"a spec task may change only scenarios, driver code and {Pending}: src/Documents.cs, src/Other?file.cs");
    }

    [Fact]
    public void Spec_without_a_scenario_fails()
    {
        var result = Evaluate(
            Task(Spec, TaskKind.Spec), null, Lines($"{Spec} Alice_adds_a_document"), null, DriverCode(), PendingFile());

        AssertFailed(result, "a spec task must add or change a scenario");
    }

    [Fact]
    public void Spec_may_add_pending_lines_only_for_itself()
    {
        var result = Evaluate(
            Task(Spec, TaskKind.Spec), Lines("older-spec Old_scenario"),
            Lines("older-spec Old_scenario", $"{Spec} Alice_adds_a_document", "other-spec Sneaky_scenario"), null,
            Scenarios(), PendingFile());

        AssertFailed(result, "a spec task may add pending lines only for itself: other-spec Sneaky_scenario");
    }

    [Fact]
    public void Spec_may_not_remove_pending_lines()
    {
        var result = Evaluate(
            Task(Spec, TaskKind.Spec), Lines("older-spec Old_scenario", "older-spec Second_scenario"),
            Lines("older-spec Second_scenario", $"{Spec} Alice_adds_a_document"), null, Scenarios(), PendingFile());

        AssertFailed(result, "a spec task may not remove pending lines: older-spec Old_scenario");
    }

    [Fact]
    public void Feature_changing_a_scenario_fails()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec), Lines($"{Spec} Alice_adds_a_document"), Lines(), null,
            Scenarios(kind: ChangeKind.Modified), PendingFile());

        AssertFailed(result, "a feature task may not change scenarios or driver code: tests/Scenarios/DocumentScenarios.cs");
    }

    [Fact]
    public void Feature_changing_driver_code_fails()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec), Lines($"{Spec} Alice_adds_a_document"), Lines(), null,
            DriverCode(), PendingFile());

        AssertFailed(result, "a feature task may not change scenarios or driver code: tests/Scenarios/Driver/Skip.cs");
    }

    [Fact]
    public void Feature_renaming_a_scenario_out_of_the_folder_fails()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec), Lines($"{Spec} Alice_adds_a_document"), Lines(), null,
            Scenarios("src/Moved.cs", ChangeKind.Renamed, oldPath: "tests/Scenarios/DocumentScenarios.cs"), PendingFile());

        AssertFailed(result, "a feature task may not change scenarios or driver code: tests/Scenarios/DocumentScenarios.cs");
    }

    [Fact]
    public void Feature_removing_its_spec_lines_passes()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec),
            Lines($"{Spec} Alice_adds_a_document", "other-spec Other_scenario", $"{Spec} Bob_rejects_a_document"),
            Lines("other-spec Other_scenario"),
            null,
            Change("src/Documents.cs"),
            PendingFile());

        AssertPassed(result, "feature task, 2 pending scenarios released");
    }

    [Fact]
    public void Feature_deleting_the_pending_file_after_releasing_every_line_passes()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec), Lines($"{Spec} Alice_adds_a_document"), null, null,
            Change(Pending, ChangeKind.Deleted));

        AssertPassed(result, "feature task, 1 pending scenarios released");
    }

    [Fact]
    public void Feature_replacing_the_pending_file_with_a_link_fails()
    {
        var result = _rung.Evaluate(Evidence(
            Project, [Change(Pending)], task: Task("approve-documents", TaskKind.Feature, Spec),
            pendingAtBase: Read(Lines($"{Spec} Alice_adds_a_document")), pendingAtHead: new FileAtCommit.NotRegular()));

        AssertFailed(result, $"the pending scenarios file is invalid: {Pending} is not a regular file at the head commit");
    }

    [Fact]
    public void Feature_replacing_a_folder_of_the_pending_file_with_a_link_fails()
    {
        var result = _rung.Evaluate(Evidence(
            Project, [Change(Pending, ChangeKind.Deleted), Change("tests/Scenarios", ChangeKind.Added)],
            task: Task("approve-documents", TaskKind.Feature, Spec),
            pendingAtBase: Read(Lines($"{Spec} Alice_adds_a_document")), pendingAtHead: new FileAtCommit.NotRegular()));

        AssertFailed(result, $"the pending scenarios file is invalid: {Pending} is not a regular file at the head commit");
    }

    [Fact]
    public void Feature_keeping_a_line_of_its_spec_fails()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec),
            Lines($"{Spec} Alice_adds_a_document", $"{Spec} Bob_rejects_a_document"), Lines($"{Spec} Bob_rejects_a_document"),
            null,
            PendingFile());

        AssertFailed(
            result,
            $"a feature task must remove exactly the pending lines of its spec dependencies (missing removal: {Spec} Bob_rejects_a_document)");
        Assert.Contains("missing removal", result.Summary);
    }

    [Fact]
    public void Feature_removing_another_tasks_line_fails()
    {
        var result = Evaluate(
            Task("approve-documents", TaskKind.Feature, Spec),
            Lines($"{Spec} Alice_adds_a_document", "other-spec Other_scenario"), Lines($"{Spec} New_scenario"), null,
            PendingFile());

        AssertFailed(
            result,
            "a feature task must remove exactly the pending lines of its spec dependencies "
            + $"(unexpected change: {Spec} New_scenario, other-spec Other_scenario)");
        Assert.Contains("unexpected change", result.Summary);
    }

    [Fact]
    public void Fix_may_add_a_scenario_file()
    {
        var result = Evaluate(
            Task("fix-approval", TaskKind.Fix), Lines("older-spec Old_scenario"), Lines("older-spec Old_scenario"), null,
            Scenarios(), Change("src/Documents.cs"));

        AssertPassed(result, "fix task, scenarios only added");
    }

    [Fact]
    public void Fix_may_add_lines_to_a_scenario_file()
    {
        var result = Evaluate(Task("fix-approval", TaskKind.Fix), null, null, null, Scenarios(kind: ChangeKind.Modified));

        AssertPassed(result, "fix task, scenarios only added");
    }

    [Fact]
    public void Fix_changing_an_existing_scenario_line_fails()
    {
        var result = Evaluate(
            Task("fix-approval", TaskKind.Fix), null, null, null,
            Scenarios(kind: ChangeKind.Modified, removed: ["[Fact] public void Old() {}"]),
            Scenarios("tests/Scenarios/Deleted_Scenarios.cs", ChangeKind.Deleted));

        AssertFailed(
            result,
            "a fix task may only add scenarios: tests/Scenarios/DocumentScenarios.cs, tests/Scenarios/Deleted_Scenarios.cs");
    }

    [Fact]
    public void Fix_renaming_a_scenario_file_fails()
    {
        var result = Evaluate(
            Task("fix-approval", TaskKind.Fix), null, null, null,
            Scenarios("tests/Scenarios/NewScenarios.cs", ChangeKind.Renamed, oldPath: "tests/Scenarios/OldScenarios.cs"));

        AssertFailed(
            result, "a fix task may only add scenarios: tests/Scenarios/NewScenarios.cs, tests/Scenarios/OldScenarios.cs");
    }

    [Fact]
    public void Fix_modifying_a_binary_scenario_file_fails()
    {
        var result = Evaluate(
            Task("fix-approval", TaskKind.Fix), null, null, null, Change("tests/Scenarios/DocumentScenarios.cs", binary: true));

        AssertFailed(result, "a fix task may only add scenarios: tests/Scenarios/DocumentScenarios.cs");
    }

    [Fact]
    public void Fix_may_not_touch_the_pending_file()
    {
        var result = Evaluate(
            Task("fix-approval", TaskKind.Fix), Lines("older-spec Old_scenario"), Lines(), null, PendingFile());

        AssertFailed(result, $"a fix task may not change {Pending}");
    }

    [Fact]
    public void Chore_touching_a_scenario_fails()
    {
        var result = Evaluate(Task("tidy-up", TaskKind.Chore), Lines(), Lines(), null, Scenarios(), DriverCode(), PendingFile());

        AssertFailed(
            result,
            $"a chore may not change scenarios, driver code or {Pending}: tests/Scenarios/DocumentScenarios.cs, tests/Scenarios/Driver/Skip.cs, {Pending}");
    }

    [Fact]
    public void Chore_without_scenarios_passes()
    {
        var result = Evaluate(Task("tidy-up", TaskKind.Chore), null, null, null, Change("src/Documents.cs"));

        AssertPassed(result, "chore, no scenario changed");
    }
}
