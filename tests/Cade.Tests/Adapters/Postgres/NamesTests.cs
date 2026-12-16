using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Postgres;

public sealed class NamesTests
{
    [Fact]
    public void Task_state_names_round_trip()
    {
        Assert.All(Enum.GetValues<TaskState>(), state => Assert.Equal(state, TaskStateNames.Parse(TaskStateNames.ToDb(state))));
    }

    [Fact]
    public void Task_state_names_are_snake_case()
    {
        Assert.Equal("awaiting_decision", TaskStateNames.ToDb(TaskState.AwaitingDecision));
        Assert.Equal("needs_human", TaskStateNames.ToDb(TaskState.NeedsHuman));
    }

    [Fact]
    public void Task_state_display_names_agree_with_the_database_names()
    {
        Assert.All(Enum.GetValues<TaskState>(), state => Assert.Equal(TaskStateNames.ToDb(state), state.Name));
    }

    [Fact]
    public void Task_kind_names_round_trip()
    {
        Assert.All(Enum.GetValues<TaskKind>(), kind => Assert.Equal(kind, TaskKindNames.Parse(TaskKindNames.ToDb(kind))));
    }

    [Fact]
    public void Task_source_names_round_trip()
    {
        Assert.All(Enum.GetValues<TaskSource>(), source => Assert.Equal(source, TaskSourceNames.Parse(TaskSourceNames.ToDb(source))));
    }

    [Fact]
    public void Task_source_names_are_snake_case()
    {
        Assert.Equal("file", TaskSourceNames.ToDb(TaskSource.File));
        Assert.Equal("github_issue", TaskSourceNames.ToDb(TaskSource.GitHubIssue));
    }

    [Fact]
    public void Owner_command_kind_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<OwnerCommandKind>(),
            kind => Assert.Equal(kind, OwnerCommandKindNames.Parse(OwnerCommandKindNames.ToDb(kind))));
    }

    [Fact]
    public void Owner_command_kind_names_are_lowercase()
    {
        Assert.Equal("answer", OwnerCommandKindNames.ToDb(OwnerCommandKind.Answer));
        Assert.Equal("retry", OwnerCommandKindNames.ToDb(OwnerCommandKind.Retry));
        Assert.Equal("fix", OwnerCommandKindNames.ToDb(OwnerCommandKind.Fix));
    }

    [Fact]
    public void Pull_request_status_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<PullRequestStatus>(),
            status => Assert.Equal(status, PullRequestStatusNames.Parse(PullRequestStatusNames.ToDb(status))));
    }

    [Fact]
    public void Pull_request_status_names_are_lowercase()
    {
        Assert.Equal("open", PullRequestStatusNames.ToDb(PullRequestStatus.Open));
        Assert.Equal("merged", PullRequestStatusNames.ToDb(PullRequestStatus.Merged));
        Assert.Equal("closed", PullRequestStatusNames.ToDb(PullRequestStatus.Closed));
    }

    [Fact]
    public void Outbox_type_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<OutboxActionType>(),
            type => Assert.Equal(type, OutboxActionTypeNames.Parse(OutboxActionTypeNames.ToDb(type))));
    }

    [Fact]
    public void Outbox_type_names_match_the_key_names()
    {
        Assert.All(Enum.GetValues<OutboxActionType>(), type => Assert.Equal(type.KeyName, OutboxActionTypeNames.ToDb(type)));
    }

    [Fact]
    public void Merge_recommendation_names_round_trip()
    {
        Assert.All(
            Enum.GetValues<MergeRecommendation>(),
            recommendation => Assert.Equal(recommendation, MergeRecommendationNames.Parse(MergeRecommendationNames.ToDb(recommendation))));
    }

    [Fact]
    public void Merge_recommendation_names_are_the_proposal_values_of_the_decisions_table()
    {
        Assert.Equal("merge_as_is", MergeRecommendationNames.ToDb(MergeRecommendation.MergeAsIs));
        Assert.Equal("needs_owner", MergeRecommendationNames.ToDb(MergeRecommendation.NeedsOwner));
    }

    [Fact]
    public void Run_kind_names_are_lowercase()
    {
        Assert.Equal("implement", RunKindNames.ToDb(RunKind.Implement));
        Assert.Equal("fix", RunKindNames.ToDb(RunKind.Fix));
    }

    [Fact]
    public void Run_outcome_names_are_snake_case()
    {
        Assert.Equal("committed", RunOutcomeNames.ToDb(RunOutcome.Committed));
        Assert.Equal("orchestrator_error", RunOutcomeNames.ToDb(RunOutcome.OrchestratorError));
    }

    [Fact]
    public void Reviewed_outcome_name_is_reviewed() => Assert.Equal("reviewed", RunOutcomeNames.ToDb(RunOutcome.Reviewed));

    [Fact]
    public void Unknown_name_throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TaskStateNames.Parse("bogus"));

        Assert.Contains("bogus", ex.Message);
    }
}
