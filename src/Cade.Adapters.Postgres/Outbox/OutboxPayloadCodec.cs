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

    public static object Deserialize(OutboxActionType type, string json)
    {
        switch (type)
        {
            case OutboxActionType.PushBranch:
                var push = Read<PushDto>(json);
                return new PushBranchPayload(
                    RepositoryId.Parse(push.Repository), WorkspaceLocation.Parse(push.Workspace), AgentBranch.Parse(push.Branch),
                    CommitId.Parse(push.BaseCommit), CommitId.Parse(push.Commit),
                    push.FastForwardOnly);
            case OutboxActionType.OpenPullRequest:
                var pullRequest = Read<PullRequestDto>(json);
                return new OpenPullRequestPayload(new PullRequestDraft(
                    RepositoryId.Parse(pullRequest.Repository), AgentBranch.Parse(pullRequest.Head),
                    BranchName.Parse(pullRequest.Base), TaskTitle.Parse(pullRequest.Title), pullRequest.Body),
                    pullRequest.UpdateOnly, pullRequest.Number);
            case OutboxActionType.AddLabels:
                var labels = Read<LabelsDto>(json);
                return new AddLabelsPayload(
                    RepositoryId.Parse(labels.Repository), FromDto(labels.Target), WritableLabels(labels.Labels));
            case OutboxActionType.RemoveLabels:
                var removed = Read<LabelsDto>(json);
                return new RemoveLabelsPayload(
                    RepositoryId.Parse(removed.Repository), FromDto(removed.Target), WritableLabels(removed.Labels));
            case OutboxActionType.PostComment:
                var comment = Read<CommentDto>(json);
                return new PostCommentPayload(RepositoryId.Parse(comment.Repository), FromDto(comment.Target), comment.Body);
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }

    private static string Write<T>(T dto) => JsonSerializer.Serialize(dto, Options);

    private static T Read<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new InvalidOperationException($"Outbox payload of type {typeof(T).Name} is a null document.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Outbox payload of type {typeof(T).Name} is malformed, {ex.Message}", ex);
        }
    }

    private static string[] WritableLabels(string[] labels)
    {
        foreach (var label in labels.Where(label => !AgentLabels.Writable.Contains(label)))
        {
            throw new InvalidInputException($"Outbox payload label '{label}' is not one CADE writes.");
        }

        return labels;
    }

    private static TargetDto ToDto(IssueTarget target) => new(target.IssueNumber, target.PullRequestHead?.Value);

    private static IssueTarget FromDto(TargetDto target) => (target.IssueNumber, target.PullRequestHead) switch
    {
        ({ } number, null) => IssueTarget.Issue(number),
        (null, { } head) => IssueTarget.PullRequestFor(AgentBranch.Parse(head)),
        _ => throw new InvalidInputException("An outbox target must name an issue number or a pull request head, not both."),
    };

    private sealed record PushDto(string Repository, string Workspace, string Branch, string BaseCommit, string Commit, bool FastForwardOnly = false);

    private sealed record PullRequestDto(
        string Repository, string Head, string Base, string Title, string Body, bool UpdateOnly = false, int? Number = null);

    private sealed record LabelsDto(string Repository, TargetDto Target, string[] Labels);

    private sealed record CommentDto(string Repository, TargetDto Target, string Body);

    private sealed record TargetDto(int? IssueNumber, string? PullRequestHead);
}
