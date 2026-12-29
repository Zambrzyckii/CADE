using System.Text.Json;
using Cade.Adapters.ClaudeCode.Answers.Verdict;
using Cade.Application.Agents;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Domain;

public sealed class EnumNamesTests
{
    [Fact]
    public void Every_value_has_its_snake_case_name_and_reads_back()
    {
        var tables = new[] { typeof(TaskState).Assembly, typeof(OutboxActionType).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.EndsWith("Names", StringComparison.Ordinal) && type.GetMethod("Parse") is not null)
            .ToList();

        Assert.NotEmpty(tables);
        foreach (var table in tables)
        {
            var parse = table.GetMethod("Parse")!;
            var name = table.GetMethod("Name", [parse.ReturnType])!;
            foreach (var value in Enum.GetValues(parse.ReturnType))
            {
                var text = Assert.IsType<string>(name.Invoke(null, [value]));

                Assert.Equal((table, SnakeCase($"{value}")), (table, text));
                Assert.Equal(value, parse.Invoke(null, [text]));
            }
        }
    }

    [Fact]
    public void Task_state_names_round_trip()
    {
        Assert.All(Enum.GetValues<TaskState>(), state => Assert.Equal(state, TaskStateNames.Parse(TaskStateNames.Name(state))));
    }

    [Fact]
    public void Task_state_names_are_snake_case()
    {
        Assert.Equal("awaiting_decision", TaskStateNames.Name(TaskState.AwaitingDecision));
        Assert.Equal("needs_human", TaskStateNames.Name(TaskState.NeedsHuman));
    }

    [Fact]
    public void Task_state_display_names_agree_with_the_database_names()
    {
        Assert.All(Enum.GetValues<TaskState>(), state => Assert.Equal(TaskStateNames.Name(state), state.Name));
    }

    [Fact]
    public void Task_kind_names_round_trip()
    {
        Assert.All(Enum.GetValues<TaskKind>(), kind => Assert.Equal(kind, TaskKindNames.Parse(TaskKindNames.Name(kind))));
    }

    [Fact]
    public void Task_source_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<TaskSource>(),
            source => Assert.Equal(source, TaskSourceNames.Parse(TaskSourceNames.Name(source))));
    }

    [Fact]
    public void Task_source_names_are_snake_case()
    {
        Assert.Equal("file", TaskSourceNames.Name(TaskSource.File));
        Assert.Equal("github_issue", TaskSourceNames.Name(TaskSource.GitHubIssue));
    }

    [Fact]
    public void Continuation_source_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<ContinuationSource>(),
            source => Assert.Equal(source, ContinuationSourceNames.Parse(ContinuationSourceNames.Name(source))));
    }

    [Fact]
    public void Continuation_source_names_are_snake_case()
    {
        Assert.Equal("owner", ContinuationSourceNames.Name(ContinuationSource.Owner));
        Assert.Equal("external_review", ContinuationSourceNames.Name(ContinuationSource.ExternalReview));
    }

    [Fact]
    public void Owner_command_kind_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<OwnerCommandKind>(),
            kind => Assert.Equal(kind, OwnerCommandKindNames.Parse(OwnerCommandKindNames.Name(kind))));
    }

    [Fact]
    public void Owner_command_kind_names_are_lowercase()
    {
        Assert.Equal("answer", OwnerCommandKindNames.Name(OwnerCommandKind.Answer));
        Assert.Equal("retry", OwnerCommandKindNames.Name(OwnerCommandKind.Retry));
        Assert.Equal("fix", OwnerCommandKindNames.Name(OwnerCommandKind.Fix));
        Assert.Equal("approve", OwnerCommandKindNames.Name(OwnerCommandKind.Approve));
        Assert.Equal("reject", OwnerCommandKindNames.Name(OwnerCommandKind.Reject));
    }

    [Fact]
    public void Pull_request_status_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<PullRequestState>(),
            status => Assert.Equal(status, PullRequestStateNames.Parse(PullRequestStateNames.Name(status))));
    }

    [Fact]
    public void Pull_request_status_names_are_lowercase()
    {
        Assert.Equal("open", PullRequestStateNames.Name(PullRequestState.Open));
        Assert.Equal("merged", PullRequestStateNames.Name(PullRequestState.Merged));
        Assert.Equal("closed", PullRequestStateNames.Name(PullRequestState.Closed));
    }

    [Fact]
    public void Outbox_type_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<OutboxActionType>(),
            type => Assert.Equal(type, OutboxActionTypeNames.Parse(OutboxActionTypeNames.Name(type))));
    }

    [Fact]
    public void Outbox_type_names_match_the_key_names()
    {
        Assert.All(Enum.GetValues<OutboxActionType>(), type => Assert.Equal(type.KeyName, OutboxActionTypeNames.Name(type)));
    }

    [Fact]
    public void Merge_recommendation_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<MergeRecommendation>(),
            recommendation => Assert.Equal(
                recommendation, MergeRecommendationNames.Parse(MergeRecommendationNames.Name(recommendation))));
    }

    [Fact]
    public void Merge_recommendation_names_are_the_proposal_values_of_the_decisions_table()
    {
        Assert.Equal("merge_as_is", MergeRecommendationNames.Name(MergeRecommendation.MergeAsIs));
        Assert.Equal("needs_owner", MergeRecommendationNames.Name(MergeRecommendation.NeedsOwner));
    }

    [Fact]
    public void Review_approval_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<ReviewApproval>(),
            approval => Assert.Equal(approval, ReviewApprovalNames.Parse(ReviewApprovalNames.Name(approval))));
    }

    [Fact]
    public void Verdict_schema_names_match_the_tables()
    {
        using var schema = JsonDocument.Parse(ReviewVerdictSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(Enum.GetValues<ReviewApproval>().Select(ReviewApprovalNames.Name), SchemaNames(properties, "decision"));
        Assert.Equal(
            Enum.GetValues<MergeRecommendation>().Select(MergeRecommendationNames.Name),
            SchemaNames(properties, "recommendation"));
    }

    [Fact]
    public void Run_kind_names_round_trip()
    {
        Assert.All(Enum.GetValues<RunKind>(), kind => Assert.Equal(kind, RunKindNames.Parse(RunKindNames.Name(kind))));
    }

    [Fact]
    public void Run_kind_names_are_lowercase()
    {
        Assert.Equal("implement", RunKindNames.Name(RunKind.Implement));
        Assert.Equal("fix", RunKindNames.Name(RunKind.Fix));
        Assert.Equal("plan", RunKindNames.Name(RunKind.Plan));
        Assert.Equal("sweep", RunKindNames.Name(RunKind.Sweep));
        Assert.Equal("triage", RunKindNames.Name(RunKind.Triage));
    }

    [Fact]
    public void Run_outcome_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<RunOutcome>(),
            outcome => Assert.Equal(outcome, RunOutcomeNames.Parse(RunOutcomeNames.Name(outcome))));
    }

    [Fact]
    public void Run_outcome_names_are_snake_case()
    {
        Assert.Equal("committed", RunOutcomeNames.Name(RunOutcome.Committed));
        Assert.Equal("orchestrator_error", RunOutcomeNames.Name(RunOutcome.OrchestratorError));
        Assert.Equal("planned", RunOutcomeNames.Name(RunOutcome.Planned));
        Assert.Equal("swept", RunOutcomeNames.Name(RunOutcome.Swept));
        Assert.Equal("triaged", RunOutcomeNames.Name(RunOutcome.Triaged));
    }

    [Fact]
    public void Reviewed_outcome_name_is_reviewed() => Assert.Equal("reviewed", RunOutcomeNames.Name(RunOutcome.Reviewed));

    [Fact]
    public void Finding_source_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<FindingSource>(),
            source => Assert.Equal(source, FindingSourceNames.Parse(FindingSourceNames.Name(source))));
    }

    [Fact]
    public void Finding_source_names_are_lowercase()
    {
        Assert.Equal("reviewer", FindingSourceNames.Name(FindingSource.Reviewer));
        Assert.Equal("sweep", FindingSourceNames.Name(FindingSource.Sweep));
    }

    [Fact]
    public void Finding_verdict_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<FindingVerdict>(),
            verdict => Assert.Equal(verdict, FindingVerdictNames.Parse(FindingVerdictNames.Name(verdict))));
    }

    [Fact]
    public void Finding_verdict_names_are_lowercase()
    {
        Assert.Equal("file", FindingVerdictNames.Name(FindingVerdict.File));
        Assert.Equal("reject", FindingVerdictNames.Name(FindingVerdict.Reject));
        Assert.Equal("duplicate", FindingVerdictNames.Name(FindingVerdict.Duplicate));
    }

    [Fact]
    public void Job_outcome_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<JobOutcome>(),
            outcome => Assert.Equal(outcome, JobOutcomeNames.Parse(JobOutcomeNames.Name(outcome))));
    }

    [Fact]
    public void Job_outcome_names_are_snake_case()
    {
        Assert.Equal("done", JobOutcomeNames.Name(JobOutcome.Done));
        Assert.Equal("gate_closed", JobOutcomeNames.Name(JobOutcome.GateClosed));
        Assert.Equal("preflight_failed", JobOutcomeNames.Name(JobOutcome.PreflightFailed));
        Assert.Equal("no_sweep_skill", JobOutcomeNames.Name(JobOutcome.NoSweepSkill));
        Assert.Equal("cap_reached", JobOutcomeNames.Name(JobOutcome.CapReached));
        Assert.Equal("window_ended", JobOutcomeNames.Name(JobOutcome.WindowEnded));
        Assert.Equal("failed", JobOutcomeNames.Name(JobOutcome.Failed));
    }

    [Fact]
    public void Job_progress_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<JobProgress>(),
            progress => Assert.Equal(progress, JobProgressNames.Parse(JobProgressNames.Name(progress))));
    }

    [Fact]
    public void Job_progress_names_are_lowercase()
    {
        Assert.Equal("none", JobProgressNames.Name(JobProgress.None));
        Assert.Equal("swept", JobProgressNames.Name(JobProgress.Swept));
        Assert.Equal("triaged", JobProgressNames.Name(JobProgress.Triaged));
    }

    [Fact]
    public void Agent_document_outcome_names_round_trip()
    {
        string[] words =
        [
            "kept", "text_too_large", "not_text", "linked", "too_many_pictures", "picture_too_large", "not_a_picture",
            "picture_holds_secret", "not_stored",
        ];

        Assert.All(
            Enum.GetValues<AgentDocumentOutcome>(),
            outcome => Assert.Equal(outcome, AgentDocumentOutcomeNames.Parse(AgentDocumentOutcomeNames.Name(outcome))));
        Assert.Equal(words, Enum.GetValues<AgentDocumentOutcome>().Select(AgentDocumentOutcomeNames.Name));
    }

    [Fact]
    public void Repository_item_kind_names_round_trip()
    {
        Assert.All(Enum.GetValues<RepositoryItemKind>(), kind => Assert.Equal(
            kind, RepositoryItemKindNames.Parse(RepositoryItemKindNames.Name(kind))));
    }

    [Fact]
    public void Repository_item_state_names_round_trip()
    {
        Assert.All(Enum.GetValues<RepositoryItemState>(), state => Assert.Equal(
            state, RepositoryItemStateNames.Parse(RepositoryItemStateNames.Name(state))));
    }

    [Fact]
    public void Commit_checks_status_names_round_trip()
    {
        Assert.All(Enum.GetValues<CommitChecksStatus>(), status => Assert.Equal(
            status, CommitChecksStatusNames.Parse(CommitChecksStatusNames.Name(status))));
    }

    [Fact]
    public void Agent_role_names_round_trip()
    {
        Assert.All(Enum.GetValues<AgentRole>(), role => Assert.Equal(role, AgentRoleNames.Parse(AgentRoleNames.Name(role))));
    }

    [Fact]
    public void Agent_role_names_are_lowercase()
    {
        string[] words = ["writer", "reviewer", "planner", "sweep", "triage"];

        Assert.Equal(words, Enum.GetValues<AgentRole>().Select(AgentRoleNames.Name));
        Assert.False(AgentRoleNames.TryParse("checks", out _));
    }

    [Fact]
    public void Unknown_name_throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => TaskStateNames.Parse("bogus"));

        Assert.Contains("bogus", ex.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskSourceNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => OwnerCommandKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => PullRequestStateNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxActionTypeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MergeRecommendationNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReviewApprovalNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunKindNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunOutcomeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingSourceNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingVerdictNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobOutcomeNames.Parse("bogus"));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobProgressNames.Parse("bogus"));
    }

    [Fact]
    public void Unknown_name_is_not_parsed()
    {
        Assert.False(TaskStateNames.TryParse("bogus", out _));
        Assert.False(TaskKindNames.TryParse("bogus", out _));
        Assert.False(TaskSourceNames.TryParse("bogus", out _));
        Assert.False(OwnerCommandKindNames.TryParse("bogus", out _));
        Assert.False(PullRequestStateNames.TryParse("bogus", out _));
        Assert.False(OutboxActionTypeNames.TryParse("bogus", out _));
        Assert.False(MergeRecommendationNames.TryParse("bogus", out _));
        Assert.False(ReviewApprovalNames.TryParse("bogus", out _));
        Assert.False(RunKindNames.TryParse("bogus", out _));
        Assert.False(RunOutcomeNames.TryParse("bogus", out _));
        Assert.False(FindingSourceNames.TryParse("bogus", out _));
        Assert.False(FindingVerdictNames.TryParse("bogus", out _));
        Assert.False(JobOutcomeNames.TryParse("bogus", out _));
        Assert.False(JobProgressNames.TryParse("bogus", out _));
    }

    private static string SnakeCase(string word) =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(word.Replace("GitHub", "Github", StringComparison.Ordinal));

    private static IEnumerable<string?> SchemaNames(JsonElement properties, string field) =>
        properties.GetProperty(field).GetProperty("enum").EnumerateArray().Select(name => name.GetString());
}
