using System.Text.Json;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Postgres.Outbox;

internal static class OutboxPayloadCodec
{
    private const string Table = "outbox_actions";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Serialize(object payload) => payload switch
    {
        PushBranchPayload p => Write(new PushDto(
            p.Repository.ToString(), p.Workspace.Value, p.Branch.Value, p.BaseCommit.Value, p.Commit.Value,
            p.FastForwardOnly)),
        OpenPullRequestPayload p => Write(new PullRequestDto(
            p.Draft.Repository.ToString(), p.Draft.Head.Value, p.Draft.Base.Value, p.Draft.Title.Value, p.Draft.Body,
            p.UpdateOnly, p.Number)),
        AddLabelsPayload p => Write(new LabelsDto(p.Repository.ToString(), ToDto(p.Target), [.. p.Labels])),
        RemoveLabelsPayload p => Write(new LabelsDto(p.Repository.ToString(), ToDto(p.Target), [.. p.Labels])),
        PostCommentPayload p => Write(new CommentDto(p.Repository.ToString(), ToDto(p.Target), p.Body)),
        _ => throw new InvalidOperationException($"Outbox payload type {payload.GetType().FullName} is not supported."),
    };

    // A payload that is no valid JSON of its type, holds a value its value object refuses or breaks a rule of the outbox
    // throws StoredDataException naming the action by its idempotency key.
    public static object Deserialize(string key, OutboxActionType type, string json)
    {
        try
        {
            return ReadPayload(key, type, json);
        }
        catch (Exception exception) when (exception is JsonException or InvalidInputException)
        {
            throw new StoredDataException(
                table: Table, key: key, reason: $"its payload is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    private static object ReadPayload(string key, OutboxActionType type, string json)
    {
        switch (type)
        {
            case OutboxActionType.PushBranch:
                var push = Read<PushDto>(key: key, json: json);
                return new PushBranchPayload(
                    RepositoryId.Parse(push.Repository), WorkspaceLocation.Parse(push.Workspace), AgentBranch.Parse(push.Branch),
                    CommitId.Parse(push.BaseCommit), CommitId.Parse(push.Commit),
                    push.FastForwardOnly);
            case OutboxActionType.OpenPullRequest:
                var pullRequest = Read<PullRequestDto>(key: key, json: json);
                return new OpenPullRequestPayload(new PullRequestDraft(
                    RepositoryId.Parse(pullRequest.Repository), AgentBranch.Parse(pullRequest.Head),
                    BranchName.Parse(pullRequest.Base), TaskTitle.Parse(pullRequest.Title), pullRequest.Body),
                    pullRequest.UpdateOnly, pullRequest.Number);
            case OutboxActionType.AddLabels:
                var labels = Read<LabelsDto>(key: key, json: json);
                return new AddLabelsPayload(
                    RepositoryId.Parse(labels.Repository), FromDto(key, labels.Target), WritableLabels(key, labels.Labels));
            case OutboxActionType.RemoveLabels:
                var removed = Read<LabelsDto>(key: key, json: json);
                return new RemoveLabelsPayload(
                    RepositoryId.Parse(removed.Repository), FromDto(key, removed.Target), WritableLabels(key, removed.Labels));
            case OutboxActionType.PostComment:
                var comment = Read<CommentDto>(key: key, json: json);
                return new PostCommentPayload(RepositoryId.Parse(comment.Repository), FromDto(key, comment.Target), comment.Body);
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }

    private static string Write<T>(T dto) => JsonSerializer.Serialize(dto, Options);

    private static T Read<T>(string key, string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
            ?? throw new StoredDataException(table: Table, key: key, reason: "its payload is a null document");

    private static string[] WritableLabels(string key, string[] labels)
    {
        foreach (var label in labels.Where(label => !AgentLabels.Writable.Contains(label)))
        {
            throw new StoredDataException(table: Table, key: key, reason: $"its payload label '{label}' is not one CADE writes");
        }

        return labels;
    }

    private static TargetDto ToDto(IssueTarget target) => new(target.IssueNumber, target.PullRequestHead?.Value);

    private static IssueTarget FromDto(string key, TargetDto target) => (target.IssueNumber, target.PullRequestHead) switch
    {
        ({ } number, null) => IssueTarget.Issue(number),
        (null, { } head) => IssueTarget.PullRequestFor(AgentBranch.Parse(head)),
        _ => throw new StoredDataException(
            table: Table, key: key, reason: "its payload target must name an issue number or a pull request head, not both"),
    };

    private sealed record PushDto(string Repository, string Workspace, string Branch, string BaseCommit, string Commit, bool FastForwardOnly = false);

    private sealed record PullRequestDto(
        string Repository, string Head, string Base, string Title, string Body, bool UpdateOnly = false, int? Number = null);

    private sealed record LabelsDto(string Repository, TargetDto Target, string[] Labels);

    private sealed record CommentDto(string Repository, TargetDto Target, string Body);

    private sealed record TargetDto(int? IssueNumber, string? PullRequestHead);
}
