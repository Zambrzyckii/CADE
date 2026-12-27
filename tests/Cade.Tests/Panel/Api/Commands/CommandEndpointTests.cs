using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Domain.Repositories;
using Dapper;

namespace Cade.Tests.Panel.Api.Commands;

[Trait("Category", "Postgres")]
public sealed class CommandEndpointTests : IAsyncLifetime
{
    private const string Form = "7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10";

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

    [Theory]
    [InlineData("awaiting_answer", true, 1, "answer")]
    [InlineData("awaiting_answer", true, 2, "retry")]
    [InlineData("awaiting_answer", false, 2, "answer")]
    public async Task A_command_the_task_does_not_take_is_refused(string status, bool hasIssue, int attempt, string kind)
    {
        var task = await TaskAsync(status, attempt: 2, hasIssue: hasIssue);

        using var response = await SendAsync(task, new { attempt, kind, text = "Go on.", form = Form });

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, "The task does not take this command now.");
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

    private async Task<HttpResponseMessage> PostAsync(string path, HttpContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("Origin", string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{_panel.Port}"));
        return await _panel.Client.SendAsync(request, Ct);
    }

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

    private Task<int> ActionsAsync() => ScalarAsync<int>("select count(*)::int from outbox_actions");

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
