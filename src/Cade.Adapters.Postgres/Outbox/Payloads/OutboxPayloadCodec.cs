using System.Text.Json;
using Cade.Adapters.Postgres.Jsonb;
using Cade.Adapters.Postgres.Outbox.Payloads.Items;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal static class OutboxPayloadCodec
{
    internal const string Table = "outbox_actions";

    private static readonly JsonSerializerOptions Options = new(Json.Database)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static string Serialize(object payload) => payload switch
    {
        PushBranchPayload p => Write(PushDto.From(p)),
        OpenPullRequestPayload p => Write(PullRequestDto.From(p)),
        UpdatePullRequestPayload p => Write(PullRequestDto.From(p)),
        AddLabelsPayload p => Write(LabelsDto.From(p)),
        RemoveLabelsPayload p => Write(LabelsDto.From(p)),
        PostCommentPayload p => Write(CommentDto.From(p)),
        CreateIssuePayload p => Write(CreateIssueDto.From(p)),
        CloseIssuePayload p => Write(CloseIssueDto.From(p)),
        PostCommandPayload p => Write(CommandDto.From(p)),
        CloseIssueSilentlyPayload p => Write(CloseIssueSilentlyDto.From(p)),
        MergePullRequestPayload p => Write(MergePullRequestDto.From(p)),
        ClosePullRequestPayload p => Write(ClosePullRequestDto.From(p)),
        PostOwnerCommentPayload p => Write(PostOwnerCommentDto.From(p)),
        ChangeLabelsPayload p => Write(ChangeLabelsDto.From(p)),
        StartIssuePayload p => Write(StartIssueDto.From(p)),
        _ => throw new InvalidOperationException($"Outbox payload type {payload.GetType().FullName} is not supported."),
    };

    public static object Deserialize(string key, OutboxActionType type, string json)
    {
        try
        {
            return type switch
            {
                OutboxActionType.PushBranch => Read<PushDto>(key: key, json: json).ToPayload(),
                OutboxActionType.OpenPullRequest => Read<PullRequestDto>(key: key, json: json).ToPayload(key),
                OutboxActionType.AddLabels => Read<LabelsDto>(key: key, json: json).ToAddLabels(key),
                OutboxActionType.RemoveLabels => Read<LabelsDto>(key: key, json: json).ToRemoveLabels(key),
                OutboxActionType.PostComment => Read<CommentDto>(key: key, json: json).ToPayload(key),
                OutboxActionType.CreateIssue => Read<CreateIssueDto>(key: key, json: json).ToPayload(key),
                OutboxActionType.CloseIssue => Read<CloseIssueDto>(key: key, json: json).ToPayload(),
                OutboxActionType.PostCommand => Read<CommandDto>(key: key, json: json).ToPayload(key),
                OutboxActionType.CloseIssueSilently => Read<CloseIssueSilentlyDto>(key: key, json: json).ToPayload(),
                OutboxActionType.MergePullRequest => Read<MergePullRequestDto>(key: key, json: json).ToPayload(),
                OutboxActionType.ClosePullRequest => Read<ClosePullRequestDto>(key: key, json: json).ToPayload(),
                OutboxActionType.PostOwnerComment => Read<PostOwnerCommentDto>(key: key, json: json).ToPayload(),
                OutboxActionType.ChangeLabels => Read<ChangeLabelsDto>(key: key, json: json).ToPayload(),
                OutboxActionType.StartIssue => Read<StartIssueDto>(key: key, json: json).ToPayload(),
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
            };
        }
        catch (InvalidInputException exception)
        {
            throw new StoredDataException(
                table: Table, key: key, reason: $"its payload is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    private static string Write<T>(T dto) => JsonSerializer.Serialize(dto, Options);

    private static T Read<T>(string key, string json) =>
        Json.Read<T>(json: json, options: Options, table: Table, key: key, what: "payload")
            ?? throw new StoredDataException(table: Table, key: key, reason: "its payload is a null document");
}
