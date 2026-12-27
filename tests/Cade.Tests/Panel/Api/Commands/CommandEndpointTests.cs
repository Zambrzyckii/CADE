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

    private async Task<long> TaskAsync(string status, int attempt = 1)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<long>(
            """
            with task as (
                insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt)
                values ('file', 'sample', 'sample', 'chore', 'test/sample', 'main', 'sample', 'spec', @status, @attempt)
                returning id
            )
            insert into issues (repo, number, task_id) select 'test/sample', 12, id from task returning task_id
            """,
            new { status, attempt });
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

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
