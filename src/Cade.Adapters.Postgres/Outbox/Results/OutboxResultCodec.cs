using System.Text.Json;
using Cade.Adapters.Postgres.Jsonb;
using Cade.Application.Outbox.Dispatch;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Adapters.Postgres.Outbox.Results;

internal static class OutboxResultCodec
{
    private const string Table = "outbox_actions";

    internal static string ResultJson(PullRequestRef? pullRequest, long? commentId, IssueNumber? issue)
    {
        var fields = new Dictionary<string, object>();
        if (pullRequest is not null)
        {
            fields["pullRequest"] = new { number = pullRequest.Number, url = pullRequest.Url.AbsoluteUri };
        }

        if (commentId is { } id)
        {
            fields["commentId"] = id;
        }

        if (issue is { } number)
        {
            fields["issue"] = number.Value;
        }

        return JsonSerializer.Serialize(fields);
    }

    internal static OutboxResult ReadResult(string key, string? json)
    {
        var dto = json is null
            ? null
            : Json.Read<ResultDto>(json: json, options: Json.Database, table: Table, key: key, what: "result");
        return dto switch
        {
            { Issue: { } issue } => new OutboxResult.IssueCreated(new IssueNumber(issue)),
            { CommentId: { } comment } => new OutboxResult.CommentPosted(comment),
            { PullRequest: { } pullRequest } => new OutboxResult.PullRequestOpened(
                new PullRequestRef(pullRequest.Number, new Uri(pullRequest.Url))),
            _ => new OutboxResult.Done(),
        };
    }
}
