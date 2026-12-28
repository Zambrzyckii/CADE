using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Dapper;

namespace Cade.Tests.Panel.Api.ItemActions;

[Trait("Category", "Postgres")]
public sealed class ItemActionEndpointTests : IAsyncLifetime
{
    private const string Form = "7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10";
    private const string OtherForm = "2c9a4e71-5b3d-4a8f-9e06-7d1f4b2a6c88";
    private const string Loopback = "127.0.0.1";
    private const string Foreign = "evil.example";
    private const string NotTakenNow = "The item does not take this now.";
    private const string NotOpen = "The copy no longer shows this item as open.";
    private const string ItemChanged = "The pull request changed since the page showed it. Look at it again.";

    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 28, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");
    private static readonly CommitId Head = CommitId.Parse(new string('a', 40));

    private PanelFixture _panel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _panel = await PanelFixture.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        if (_panel is not null)
        {
            await _panel.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_click_becomes_one_outbox_action()
    {
        await RecordAsync(Issue(1));
        var body = new { kind = "close_issue", form = Form };

        using var first = await SendAsync(1, body);
        using var second = await SendAsync(1, body);
        await ExecuteAsync("update outbox_actions set status = 'done'");
        await ExecuteAsync("update repository_items set state = 'closed'");
        using var third = await SendAsync(1, body);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, third.StatusCode);
        var row = await ScalarAsync<string>("select to_jsonb(o)::text from outbox_actions o");
        using var stored = JsonDocument.Parse(row);
        var action = stored.RootElement;
        Assert.Equal("acme/widgets", action.GetProperty("item_repo").GetString());
        Assert.Equal(1, action.GetProperty("item_number").GetInt32());
        Assert.Equal("close_issue_silently", action.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.Null, action.GetProperty("task_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, action.GetProperty("traceparent").ValueKind);
    }

    [Fact]
    public async Task The_same_form_with_another_text_is_refused()
    {
        await RecordAsync(Issue(1));
        using var first = await SendAsync(1, new { kind = "comment", text = "The first words.", form = Form });

        using var changed = await SendAsync(1, new { kind = "comment", text = "Other words.", form = Form });

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        await AssertRefusedAsync(
            changed, HttpStatusCode.Conflict, "Your first request was already taken, so this one was not sent.");
        Assert.Equal("The first words.", await ScalarAsync<string>("select payload ->> 'text' from outbox_actions"));
    }

    [Fact]
    public async Task A_merge_of_another_commit_is_refused()
    {
        await RecordAsync(PullRequest(4));
        await ChecksPassedAsync(4);
        var moved = new { kind = "merge", head = new string('b', 40), baseBranch = "main", form = Form };

        using var otherHead = await SendAsync(4, moved);
        using var otherBase = await SendAsync(4, new { kind = "merge", head = Head.Value, baseBranch = "develop", form = Form });

        await AssertRefusedAsync(otherHead, HttpStatusCode.Conflict, ItemChanged);
        await AssertRefusedAsync(otherBase, HttpStatusCode.Conflict, ItemChanged);
        Assert.Equal(0, await ActionsAsync());
    }

    [Fact]
    public async Task A_merge_stores_the_commit_and_the_base_of_the_copy()
    {
        await RecordAsync(PullRequest(4));
        await ChecksPassedAsync(4);

        using var response = await SendAsync(4, new { kind = "merge", head = Head.Value, baseBranch = "main", form = Form });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var stored = JsonDocument.Parse(await ScalarAsync<string>("select payload::text from outbox_actions"));
        Assert.Equal(Head.Value, stored.RootElement.GetProperty("head").GetString());
        Assert.Equal("main", stored.RootElement.GetProperty("baseBranch").GetString());
    }

    [Fact]
    public async Task A_kind_that_the_item_does_not_take_is_refused()
    {
        var closed = Issue(2) with { State = RepositoryItemState.Closed, ClosedAt = Noon };
        await RecordAsync(Issue(1), closed, PullRequest(4, draft: true));
        await ChecksPassedAsync(4);
        using var waits = await SendAsync(1, new { kind = "close_issue", form = Form });

        using var draft = await SendAsync(4, new { kind = "merge", head = Head.Value, baseBranch = "main", form = OtherForm });
        using var onClosed = await SendAsync(2, new { kind = "comment", text = "Too late.", form = OtherForm });
        using var second = await SendAsync(1, new { kind = "comment", text = "One more.", form = OtherForm });

        Assert.Equal(HttpStatusCode.NoContent, waits.StatusCode);
        await AssertRefusedAsync(draft, HttpStatusCode.Conflict, NotTakenNow);
        await AssertRefusedAsync(onClosed, HttpStatusCode.Conflict, NotOpen);
        await AssertRefusedAsync(second, HttpStatusCode.Conflict, "Another action waits for this item.");
        Assert.Equal(1, await ActionsAsync());
    }

    [Theory]
    [InlineData("/retry", "CADE would read this text as a command. A command goes through the form of its task.")]
    [InlineData("Done. <!-- cade key=x -->", "The text cannot hold a marker of CADE.")]
    public async Task A_comment_that_reads_as_a_command_or_holds_a_marker_is_refused(string text, string refusal)
    {
        await RecordAsync(Issue(1));

        using var response = await SendAsync(1, new { kind = "comment", text, form = Form });

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, refusal);
        Assert.Equal(0, await ActionsAsync());
    }

    [Theory]
    [InlineData("agent", null, "'agent' is no label that the page can change.")]
    [InlineData("nope", null, "The repository has no label 'nope'.")]
    [InlineData("bug", "bug", "'bug' cannot be added and removed at once.")]
    public async Task A_label_of_CADE_an_unknown_label_and_a_label_in_both_lists_are_refused(
        string added, string? removed, string refusal)
    {
        await RecordAsync(Issue(1));
        string[] remove = removed is null ? [] : [removed];

        using var response = await SendAsync(1, new { kind = "change_labels", add = new[] { added }, remove, form = Form });

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, refusal);
        Assert.Equal(0, await ActionsAsync());
    }

    [Theory]
    [InlineData(1, "delete", Form, HttpStatusCode.BadRequest, "The panel knows no such action.")]
    [InlineData(1, "close_issue", "x", HttpStatusCode.BadRequest, "This request did not come from a page of the panel.")]
    [InlineData(99, "close_issue", Form, HttpStatusCode.NotFound, null)]
    public async Task An_unknown_kind_a_bad_form_and_an_unknown_item_are_refused(
        int number, string kind, string form, HttpStatusCode status, string? error)
    {
        await RecordAsync(Issue(1));

        using var response = await SendAsync(number, new { kind, form });

        Assert.Equal(status, response.StatusCode);
        if (error is not null)
        {
            await AssertRefusedAsync(response, status, error);
        }

        Assert.Equal(0, await ActionsAsync());
    }

    [Fact]
    public async Task The_origin_rule_holds_for_the_action_route()
    {
        await RecordAsync(Issue(1));

        using var response = await SendAsync(1, new { kind = "close_issue", form = Form }, origin: Foreign);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("The request needs the origin of the panel.", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, await ActionsAsync());
    }

    [Fact]
    public async Task An_item_answer_carries_its_offer()
    {
        await RecordAsync(PullRequest(4));
        await ChecksPassedAsync(4);
        var task = await DeliveredTaskAsync(pullRequest: 4);
        await MergeDecisionAsync(task);

        var delivered = await GetAsync("/api/repositories/acme/widgets/items/4");
        await ExecuteAsync("update tasks set status = 'needs_human'");
        var parked = await GetAsync("/api/repositories/acme/widgets/items/4");

        foreach (var offer in new[] { delivered.GetProperty("offer"), parked.GetProperty("offer") })
        {
            Assert.Contains("merge", TakesOf(offer));
            var merge = offer.GetProperty("merge");
            Assert.Equal("code", merge.GetProperty("gate").GetString());
            Assert.True(merge.GetProperty("readThisCommit").GetBoolean());
        }
    }

    [Fact]
    public async Task A_card_carries_what_its_item_takes()
    {
        await RecordAsync(PullRequest(4));
        await ChecksPassedAsync(4);
        await DeliveredTaskAsync(pullRequest: 4);
        await DeliveredTaskAsync(pullRequest: 5);

        var answer = await GetAsync("/api/decisions");

        var cards = answer.GetProperty("cards").EnumerateArray().ToDictionary(card => card.GetProperty("pullRequest").GetInt32());
        Assert.Contains("merge", TakesOf(cards[4].GetProperty("item")));
        Assert.Equal(JsonValueKind.Null, cards[5].GetProperty("item").ValueKind);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string error)
    {
        Assert.Equal(status, response.StatusCode);
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(error, answer.GetProperty("error").GetString());
    }

    private static IEnumerable<string?> TakesOf(JsonElement offer) =>
        offer.GetProperty("takes").EnumerateArray().Select(kind => kind.GetString());

    private static RepositoryItemSnapshot Issue(int number) => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: "A title",
        Body: "A text", Author: Owner, Labels: [], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null,
        PullRequest: null);

    private static RepositoryItemSnapshot PullRequest(int number, bool draft = false) => Issue(number) with
    {
        Kind = RepositoryItemKind.PullRequest,
        PullRequest = new PullRequestDetail(Head: Head, HeadBranch: "fix/a", BaseBranch: "main", IsDraft: draft),
    };

    private PostgresRepositoryCopyStore Store() => new(_panel.Database.DataSource);

    private Task RecordAsync(params RepositoryItemSnapshot[] items)
    {
        var watched = new WatchedRepository(Widgets, BaseBranch: "main", Owner);
        var reading = new RepositoryReading(watched, Noon, items);

        return Store().RecordFullReadingAsync(reading, ["agent", "bug", "docs"], Ct);
    }

    private Task ChecksPassedAsync(int number) => Store().RecordChecksAsync(
        new RepositoryItemId(Widgets, new IssueNumber(number)), Head, CommitChecksStatus.Passed, Noon, Ct);

    private Task<long> DeliveredTaskAsync(int pullRequest) => ScalarAsync<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, pull_request_number,
            pull_request_url, merge_state)
        values ('file', @slug, @slug, 'chore', 'Acme/Widgets', 'main', @slug, 'spec', 'delivered', @pullRequest, 'pull', 'open')
        returning id
        """,
        new { slug = $"task-{pullRequest}", pullRequest });

    private Task MergeDecisionAsync(long task) => ExecuteAsync(
        "insert into decisions (task_id, action, category, reviewed_sha) values (@task, 'merge', 'code', @head)",
        new { task, head = Head.Value });

    private async Task<HttpResponseMessage> SendAsync(int number, object body, string origin = Loopback)
    {
        var path = $"/api/repositories/acme/widgets/items/{number}/actions";
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Origin", string.Create(CultureInfo.InvariantCulture, $"http://{origin}:{_panel.Port}"));

        return await _panel.Client.SendAsync(request, Ct);
    }

    private Task<int> ActionsAsync() => ScalarAsync<int>("select count(*)::int from outbox_actions");

    private Task<JsonElement> GetAsync(string path) => _panel.Client.GetFromJsonAsync<JsonElement>(path, Ct);

    private async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(sql, parameters);
    }

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
