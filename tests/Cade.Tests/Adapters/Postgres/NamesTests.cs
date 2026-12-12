using Cade.Adapters.Postgres;
using Cade.Application.Outbox;
using Cade.Application.Queue;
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
    public void Run_kind_names_are_lowercase()
    {
        Assert.Equal("implement", RunKindNames.ToDb(RunKind.Implement));
        Assert.Equal("fix", RunKindNames.ToDb(RunKind.Fix));
    }

    [Fact]
    public void Pull_request_outcome_is_not_stored()
    {
        var error = Assert.Throws<InvalidOperationException>(() => RunOutcomeNames.ToDb(RunOutcome.PullRequestOpened));

        Assert.Equal("A run that opened a pull request is not stored.", error.Message);
    }

    [Fact]
    public void Unknown_name_throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TaskStateNames.Parse("bogus"));

        Assert.Contains("bogus", ex.Message);
    }
}
