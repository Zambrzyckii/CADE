using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Cade.Tests.Application.Outbox.Dispatch;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application.Outbox.Items;

[Trait("Category", "Postgres")]
public sealed class ItemActionRunnerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");
    private static readonly RepositoryItemId Item = new(Widgets, new IssueNumber(7));

    private static readonly RepositoryItemSnapshot Issue = new(
        Number: Item.Number, Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: "A title", Body: "A text",
        Author: Owner, Labels: [], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null, PullRequest: null);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private PostgresTestDatabase _database = null!;

    public ItemActionRunnerTests() => _items = new FakeItemHost(_host);

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        var reading = new RepositoryReading(new WatchedRepository(Widgets, BaseBranch: "main", Owner), Noon, [Issue]);
        await Copy().RecordReadingAsync(reading, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PostgresRepositoryCopyStore Copy() => new(_database.DataSource);

    private static FakeHandler Answering(OutboxResult result) =>
        new(OutboxActionType.CloseIssueSilently, (_, _) => Task.FromResult(result));

    private static FakeHandler Throwing(Exception exception) =>
        new(OutboxActionType.CloseIssueSilently, (_, _) => Task.FromException<OutboxResult>(exception));

    private Task<OutboxResult> RunAsync(FakeHandler handler, TimeSpan waited = default)
    {
        var runner = new ItemActionRunner(_items, Copy(), TimeProvider.System, NullLogger<ItemActionRunner>.Instance);
        var key = OutboxKeys.ForItem(Item, OutboxActionType.CloseIssueSilently, OutboxPurpose.For("form-a"));
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.CloseIssueSilently, IdempotencyKey: key,
            Payload: new CloseIssueSilentlyPayload(Item), Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: Item,
            Waited: waited);

        return runner.RunAsync(handler, action, SecretSet.Empty, Ct);
    }

    private async Task<IReadOnlyList<string>> StatesAsync()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<string>("select state from repository_items")];
    }

    [Fact]
    public async Task A_late_action_is_refused_and_no_handler_runs()
    {
        _items.Add(Widgets, Issue);
        _host.SetIssueState(Item.Number.Value, IssueState.Closed);
        var handler = Answering(new OutboxResult.Done());

        var error = await Assert.ThrowsAsync<OutboxRefusedException>(() => RunAsync(handler, TimeSpan.FromMinutes(11)));

        Assert.Equal(ItemRefusals.WaitedTooLong, error.Message);
        Assert.Equal(0, handler.Calls);
        Assert.Equal(["closed"], await StatesAsync());
    }

    [Fact]
    public async Task The_item_is_read_again_after_a_result_and_after_a_refusal()
    {
        _items.Add(Widgets, Issue);
        _host.SetIssueState(Item.Number.Value, IssueState.Closed);

        var result = await RunAsync(Answering(new OutboxResult.Done()));

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(["closed"], await StatesAsync());

        _host.SetIssueState(Item.Number.Value, IssueState.Open);
        var refusal = new OutboxRefusedException(ItemRefusals.NotOpen);

        var error = await Assert.ThrowsAsync<OutboxRefusedException>(() => RunAsync(Throwing(refusal)));

        Assert.Same(refusal, error);
        Assert.Equal(["open"], await StatesAsync());
    }

    [Fact]
    public async Task A_retry_reads_nothing()
    {
        _items.Add(Widgets, Issue);
        var handler = Throwing(new TransientException("GitHub answered 503"));

        await Assert.ThrowsAsync<TransientException>(() => RunAsync(handler));

        Assert.Equal(0, _items.Calls(nameof(IItemHost.FindItemAsync)));
    }

    [Fact]
    public async Task An_item_that_is_gone_leaves_the_copy()
    {
        await RunAsync(Answering(new OutboxResult.Done()));

        Assert.Empty(await StatesAsync());
    }

    [Fact]
    public async Task A_failed_reading_does_not_change_the_result()
    {
        _items.Fail(nameof(IItemHost.FindItemAsync), Widgets, "GitHub is away");

        var result = await RunAsync(Answering(new OutboxResult.CommentPosted(11)));

        Assert.Equal(new OutboxResult.CommentPosted(11), result);
        Assert.Equal(["open"], await StatesAsync());
    }
}
