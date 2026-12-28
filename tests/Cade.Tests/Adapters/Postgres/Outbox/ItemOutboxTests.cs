using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Items;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Outbox;

[Trait("Category", "Postgres")]
public sealed class ItemOutboxTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryItemId Item = new(Widgets, new IssueNumber(7));

    private PostgresTestDatabase _database = null!;
    private PostgresOutboxStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _store = new PostgresOutboxStore(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task CopyAsync(RepositoryItemState state)
    {
        var snapshot = new RepositoryItemSnapshot(
            Number: Item.Number, Kind: RepositoryItemKind.Issue, State: state, Title: "A title", Body: "A text", Author: Owner,
            Labels: [], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null, PullRequest: null);
        var reading = new RepositoryReading(new WatchedRepository(Widgets, BaseBranch: "main", Owner), Noon, [snapshot]);

        return new PostgresRepositoryCopyStore(_database.DataSource).RecordReadingAsync(reading, Ct);
    }

    private Task<ItemWriteResult> EnqueueAsync(string purpose, RepositoryItemId? item = null)
    {
        var target = item ?? Item;
        var action = new PurposedOutboxAction(
            OutboxActionType.CloseIssueSilently, new CloseIssueSilentlyPayload(target), OutboxPurpose.For(purpose));

        return _store.EnqueueForItemAsync(target, action, Ct);
    }

    private Task<ItemWriteResult> CommentAsync(string purpose, string text)
    {
        var action = new PurposedOutboxAction(
            OutboxActionType.PostOwnerComment, new PostOwnerCommentPayload(Item, text), OutboxPurpose.For(purpose));

        return _store.EnqueueForItemAsync(Item, action, Ct);
    }

    private async Task<T?> Scalar<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql);
    }

    private Task<long> CountAsync() => Scalar<long>("select count(*) from outbox_actions");

    [Fact]
    public async Task An_action_of_an_open_item_is_written_once()
    {
        await CopyAsync(RepositoryItemState.Open);

        var first = await EnqueueAsync("form-a");
        var second = await EnqueueAsync("form-a");

        Assert.Equal(new ItemWriteResult.Written(1), first);
        Assert.Equal(new ItemWriteResult.Written(0), second);
        Assert.Equal(1, await CountAsync());
        Assert.Equal(
            "acme/widgets 7",
            await Scalar<string>("select concat_ws(' ', item_repo, item_number, task_id) from outbox_actions"));
    }

    [Fact]
    public async Task A_stored_key_answers_before_the_item_is_read()
    {
        await CopyAsync(RepositoryItemState.Open);
        await EnqueueAsync("form-a");
        await CopyAsync(RepositoryItemState.Closed);

        var again = await EnqueueAsync("form-a");

        Assert.Equal(new ItemWriteResult.Written(0), again);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task The_same_key_with_another_payload_is_refused()
    {
        await CopyAsync(RepositoryItemState.Open);

        var first = await CommentAsync("form-a", "The first text.");
        var second = await CommentAsync("form-a", "Another text.");

        Assert.Equal(new ItemWriteResult.Written(1), first);
        Assert.Equal(new ItemWriteResult.OtherPayload(), second);
        Assert.Equal(1, await CountAsync());
        Assert.Equal("The first text.", await Scalar<string>("select payload ->> 'text' from outbox_actions"));
    }

    [Fact]
    public async Task An_item_that_is_not_open_takes_no_action()
    {
        await CopyAsync(RepositoryItemState.Closed);

        var closed = await EnqueueAsync("form-a");
        var unknown = await EnqueueAsync("form-a", Item with { Number = new IssueNumber(8) });

        Assert.Equal(new ItemWriteResult.ItemNotOpen(), closed);
        Assert.Equal(new ItemWriteResult.ItemNotOpen(), unknown);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task A_second_action_waits_for_the_first()
    {
        await CopyAsync(RepositoryItemState.Open);
        await EnqueueAsync("form-a");

        var second = await EnqueueAsync("form-b");

        Assert.Equal(new ItemWriteResult.ActionWaiting(), second);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task A_new_action_is_written_once_the_first_ended()
    {
        await CopyAsync(RepositoryItemState.Open);
        await EnqueueAsync("form-a");
        await using (var first = await _store.ClaimNextAsync(Ct))
        {
            await first!.CompleteAsync(new OutboxResult.Done(), Ct);
        }

        var second = await EnqueueAsync("form-b");

        Assert.Equal(new ItemWriteResult.Written(1), second);
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task A_claimed_action_carries_its_item_and_its_wait()
    {
        await CopyAsync(RepositoryItemState.Open);
        await EnqueueAsync("form-a");
        await Scalar<int>("update outbox_actions set created_at = now() - interval '11 minutes'");

        await using var claim = await _store.ClaimNextAsync(Ct);

        Assert.NotNull(claim);
        Assert.Equal(new RepositoryItemId(RepositoryId.Parse("acme/widgets"), Item.Number), claim.Action.Item);
        Assert.True(claim.Action.Waited > TimeSpan.FromMinutes(10), $"The action waited {claim.Action.Waited}.");
    }
}
