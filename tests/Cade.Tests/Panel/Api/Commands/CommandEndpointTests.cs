using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Panel.Api.Commands;
using Dapper;

namespace Cade.Tests.Panel.Api.Commands;

[Trait("Category", "Postgres")]
public sealed class CommandEndpointTests : IAsyncLifetime
{
    private const string Form = "7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10";
    private const string OtherForm = "2c9a4e71-5b3d-4a8f-9e06-7d1f4b2a6c88";
    private const string NotTakenNow = "The task does not take this command now.";
    private const string Loopback = "127.0.0.1";
    private const string Foreign = "evil.example";
    private const string OriginRefusal = "The request needs the origin of the panel.";
    private const string HostRefusal = "The panel answers to 127.0.0.1, localhost and [::1] only.";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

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
    public async Task A_command_becomes_one_outbox_action()
    {
        var task = await TaskAsync("awaiting_answer");
        var body = new { attempt = 1, kind = "answer", text = "Use the second file.", form = Form };

        using var first = await SendAsync(task, body);
        using var second = await SendAsync(task, body);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        var row = await ScalarAsync<string>("select to_jsonb(o)::text from outbox_actions o");
        using var stored = JsonDocument.Parse(row);
        var action = stored.RootElement;
        Assert.Equal("post_command", action.GetProperty("type").GetString());
        var key = action.GetProperty("idempotency_key").GetString();
        Assert.EndsWith($"/post_command/form-{Form}", key, StringComparison.Ordinal);
        var json = action.GetProperty("payload").GetRawText();
        var payload = OutboxPayloadCodec.Deserialize("row", OutboxActionType.PostCommand, json);
        var expected = new PostCommandPayload(Repository, new IssueNumber(12), OwnerCommandKind.Answer, "Use the second file.");
        Assert.Equal(expected, payload);
        Assert.Equal(JsonValueKind.Null, action.GetProperty("traceparent").ValueKind);
    }

    [Fact]
    public async Task The_same_form_with_another_text_is_refused()
    {
        var task = await TaskAsync("awaiting_answer");
        var another = new { attempt = 1, kind = "answer", text = "Use the third file.", form = Form };
        using var first = await SendAsync(task, new { attempt = 1, kind = "answer", text = "Use the second file.", form = Form });

        using var changed = await SendAsync(task, another);

        await AssertRefusedAsync(
            changed, HttpStatusCode.Conflict, "Your first text was already taken, so this one was not sent.");
        Assert.Equal("Use the second file.", await ScalarAsync<string>("select payload ->> 'text' from outbox_actions"));
    }

    [Fact]
    public async Task Another_form_waits_while_a_command_is_on_its_way()
    {
        var task = await TaskAsync("awaiting_answer");
        var another = new { attempt = 1, kind = "answer", text = "Use the third file.", form = OtherForm };
        using var first = await SendAsync(task, new { attempt = 1, kind = "answer", text = "Use the second file.", form = Form });

        using var waiting = await SendAsync(task, another);
        await PostedForAsync(CommandOffer.PollerWait - TimeSpan.FromSeconds(30));
        using var posted = await SendAsync(task, another);

        Assert.Equal(0, await OfferedKindsAsync(task));
        await AssertRefusedAsync(waiting, HttpStatusCode.Conflict, NotTakenNow);
        await AssertRefusedAsync(posted, HttpStatusCode.Conflict, NotTakenNow);
        Assert.Equal(1, await ActionsAsync());

        await PostedForAsync(CommandOffer.PollerWait);
        Assert.Equal(1, await OfferedKindsAsync(task));
        using var unanswered = await SendAsync(task, another);

        Assert.Equal(HttpStatusCode.NoContent, unanswered.StatusCode);
        Assert.Equal(2, await ActionsAsync());
    }

    [Theory]
    [InlineData("awaiting_answer", true, 1, "answer")]
    [InlineData("awaiting_answer", true, 2, "retry")]
    [InlineData("awaiting_answer", false, 2, "answer")]
    public async Task A_command_the_task_does_not_take_is_refused(string status, bool hasIssue, int attempt, string kind)
    {
        var task = await TaskAsync(status, attempt: 2, hasIssue: hasIssue);

        using var response = await SendAsync(task, new { attempt, kind, text = "Go on.", form = Form });

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, NotTakenNow);
        Assert.Equal(0, await ActionsAsync());
    }

    [Theory]
    [InlineData("", "Write the answer first.")]
    [InlineData("/retry", "An answer cannot start with a slash, because CADE would read it as a command.")]
    public async Task A_text_the_poller_would_misread_writes_nothing(string text, string refusal)
    {
        var task = await TaskAsync("awaiting_answer");

        using var response = await SendAsync(task, new { attempt = 1, kind = "answer", text, form = Form });

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, refusal);
        Assert.Equal(0, await ActionsAsync());
    }

    [Theory]
    [InlineData("merge", Form)]
    [InlineData("answer", "abc")]
    public async Task A_request_that_no_page_sends_is_refused(string kind, string form)
    {
        var task = await TaskAsync("awaiting_answer");

        using var response = await SendAsync(task, new { attempt = 1, kind, text = "Go on.", form });

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, "This request did not come from a page of the panel.");
        Assert.Equal(0, await ActionsAsync());
    }

    [Fact]
    public async Task A_stop_parks_the_task_once()
    {
        var task = await TaskAsync("running");

        using var first = await StopAsync(task, attempt: 1);
        using var second = await StopAsync(task, attempt: 1);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        await AssertRefusedAsync(
            second, HttpStatusCode.Conflict,
            "There is nothing to stop. The task is no longer in work, or it is in a newer attempt.");
        Assert.Equal("needs_human", await ScalarAsync<string>("select status from tasks"));
        Assert.Equal(OwnerStop.Reason, await ScalarAsync<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task A_stop_of_another_attempt_changes_nothing()
    {
        var task = await TaskAsync("running", attempt: 2);
        var before = await TaskRowAsync();

        using var response = await StopAsync(task, attempt: 1);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, await TaskRowAsync());
    }

    [Theory]
    [InlineData("commands", Loopback, Foreign, OriginRefusal)]
    [InlineData("commands", Loopback, null, OriginRefusal)]
    [InlineData("commands", Foreign, Foreign, HostRefusal)]
    [InlineData("stop", Loopback, Foreign, OriginRefusal)]
    [InlineData("stop", Loopback, null, OriginRefusal)]
    [InlineData("stop", Foreign, Foreign, HostRefusal)]
    public async Task A_write_needs_the_own_origin_and_host(string route, string host, string? origin, string refusal)
    {
        var task = await TaskAsync(route == "stop" ? "queued" : "awaiting_answer");
        var before = await TaskRowAsync();
        var path = $"/api/tasks/{task}/{route}";
        var body = new { attempt = 1, kind = "answer", text = "Go on.", form = Form };

        using var refused = await PostAsync(path, JsonContent.Create(body), host, origin);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(refusal, await refused.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, await ActionsAsync());
        Assert.Equal(before, await TaskRowAsync());

        using var taken = await PostAsync(path, JsonContent.Create(body));
        Assert.Equal(HttpStatusCode.NoContent, taken.StatusCode);
    }

    [Fact]
    public async Task A_body_that_is_no_json_or_names_no_attempt_answers_400()
    {
        var task = await TaskAsync("queued", attempt: 0);
        var before = await TaskRowAsync();

        foreach (var route in new[] { "commands", "stop" })
        {
            foreach (var body in new[] { "stop", "{}" })
            {
                var content = new StringContent(body, Encoding.UTF8, "application/json");

                using var response = await PostAsync($"/api/tasks/{task}/{route}", content);

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        Assert.Equal(0, await ActionsAsync());
        Assert.Equal(before, await TaskRowAsync());
    }

    [Fact]
    public async Task The_answers_carry_the_offer_and_the_notes()
    {
        var task = await TaskAsync("awaiting_answer");
        var comment = new PostCommentPayload(Repository, IssueTarget.Issue(12), "Which file?");
        await ActionAsync(task, seq: 1, OutboxActionType.PostComment, comment, OutboxStatusNames.Done);
        var command = new PostCommandPayload(Repository, new IssueNumber(12), OwnerCommandKind.Answer, "The second.");
        await ActionAsync(task, seq: 2, OutboxActionType.PostCommand, command, OutboxStatusNames.Pending);

        var decisions = await _panel.Client.GetFromJsonAsync<JsonElement>("/api/decisions", Ct);
        var answer = await _panel.Client.GetFromJsonAsync<JsonElement>($"/api/tasks/{task}", Ct);

        var card = Assert.Single(decisions.GetProperty("cards").EnumerateArray());
        AssertWaits(card.GetProperty("commands"));
        AssertWaits(answer.GetProperty("commands"));
        var note = Assert.Single(answer.GetProperty("notes").EnumerateArray());
        Assert.Equal("Which file?", note.GetProperty("text").GetString());
        Assert.False(answer.GetProperty("line").GetProperty("canStop").GetBoolean());
    }

    private static void AssertWaits(JsonElement commands)
    {
        Assert.Equal(1, commands.GetProperty("attempt").GetInt32());
        Assert.Equal("waiting", commands.GetProperty("sent").GetProperty("state").GetString());
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string error)
    {
        Assert.Equal(status, response.StatusCode);
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(error, answer.GetProperty("error").GetString());
    }

    private Task<HttpResponseMessage> SendAsync(long task, object body) =>
        PostAsync($"/api/tasks/{task}/commands", JsonContent.Create(body));

    private Task<HttpResponseMessage> StopAsync(long task, int attempt) =>
        PostAsync($"/api/tasks/{task}/stop", JsonContent.Create(new { attempt }));

    private async Task<HttpResponseMessage> PostAsync(
        string path, HttpContent content, string host = Loopback, string? origin = Loopback)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        request.Headers.Host = AddressOf(host);
        if (origin is not null)
        {
            request.Headers.Add("Origin", $"http://{AddressOf(origin)}");
        }

        return await _panel.Client.SendAsync(request, Ct);
    }

    private string AddressOf(string host) => string.Create(CultureInfo.InvariantCulture, $"{host}:{_panel.Port}");

    private async Task<long> TaskAsync(string status, int attempt = 1, bool hasIssue = true)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<long>(
            """
            with task as (
                insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt)
                values ('file', 'sample', 'sample', 'chore', 'test/sample', 'main', 'sample', 'spec', @status, @attempt)
                returning id
            ), issue as (
                insert into issues (repo, number, task_id) select 'test/sample', 12, id from task where @hasIssue
            )
            select id from task
            """,
            new { status, attempt, hasIssue });
    }

    private Task ActionAsync(long task, int seq, OutboxActionType type, object payload, string status) => ExecuteAsync(
        """
        insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, status)
        values (@task, 1, @seq, @type, @key, @payload::jsonb, @status)
        """,
        new
        {
            task,
            seq,
            type = OutboxActionTypeNames.Name(type),
            key = $"{task}/{seq}",
            payload = OutboxPayloadCodec.Serialize(payload),
            status,
        });

    private Task PostedForAsync(TimeSpan age) => ExecuteAsync(
        """update outbox_actions set status = @done, result = '{"commentId": 5}', updated_at = now() - @age""",
        new { done = OutboxStatusNames.Done, age });

    private async Task<int> OfferedKindsAsync(long task)
    {
        var answer = await _panel.Client.GetFromJsonAsync<JsonElement>($"/api/tasks/{task}", Ct);
        return answer.GetProperty("commands").GetProperty("takes").GetArrayLength();
    }

    private Task<int> ActionsAsync() => ScalarAsync<int>("select count(*)::int from outbox_actions");

    private Task<string> TaskRowAsync() => ScalarAsync<string>("select to_jsonb(t)::text from tasks t");

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(sql);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
