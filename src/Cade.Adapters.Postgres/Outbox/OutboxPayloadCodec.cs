using System.Text.Json;
using Cade.Application.Outbox;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Postgres.Outbox;

internal static class OutboxPayloadCodec
{
    private const string Table = "outbox_actions";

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
        _ => throw new InvalidOperationException($"Outbox payload type {payload.GetType().FullName} is not supported."),
    };

    /// <summary>
    /// Throws <see cref="StoredDataException"/> that names the action by its idempotency key.
    /// The cases are JSON that is invalid for the type, a value its value object refuses and a broken rule of the outbox.
    /// </summary>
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

    private sealed record PushDto(
        string Repository, string Workspace, string Branch, string BaseCommit, string Commit, bool FastForwardOnly = false)
    {
        public static PushDto From(PushBranchPayload payload) => new(
            Repository: payload.Repository.ToString(),
            Workspace: payload.Workspace.Value,
            Branch: payload.Branch.Value,
            BaseCommit: payload.BaseCommit.Value,
            Commit: payload.Commit.Value,
            FastForwardOnly: payload.Mode == PushMode.FastForward);

        public PushBranchPayload ToPayload() => new(
            Repository: RepositoryId.Parse(Repository),
            Workspace: WorkspaceLocation.Parse(Workspace),
            Branch: AgentBranch.Parse(Branch),
            BaseCommit: CommitId.Parse(BaseCommit),
            Commit: CommitId.Parse(Commit),
            Mode: FastForwardOnly ? PushMode.FastForward : PushMode.Force);
    }

    private sealed record PullRequestDto(
        string Repository, string Head, string Base, string Title, string Body, bool UpdateOnly = false, int? Number = null)
    {
        public static PullRequestDto From(OpenPullRequestPayload payload) => From(payload.Draft, updateOnly: false, number: null);

        public static PullRequestDto From(UpdatePullRequestPayload payload) =>
            From(payload.Draft, updateOnly: true, number: payload.Number);

        /// <summary>
        /// The draft is parsed before the flag is checked, so a value its value object refuses wins over a missing number.
        /// </summary>
        public object ToPayload(string key)
        {
            var draft = new PullRequestDraft(
                RepositoryId.Parse(Repository), AgentBranch.Parse(Head), BranchName.Parse(Base), TaskTitle.Parse(Title), Body);
            return (UpdateOnly, Number) switch
            {
                (false, _) => new OpenPullRequestPayload(draft),
                (true, { } number) => new UpdatePullRequestPayload(draft, number),
                _ => throw new StoredDataException(
                    table: Table, key: key, reason: "its payload sets updateOnly but no number"),
            };
        }

        private static PullRequestDto From(PullRequestDraft draft, bool updateOnly, int? number) => new(
            Repository: draft.Repository.ToString(),
            Head: draft.Head.Value,
            Base: draft.Base.Value,
            Title: draft.Title.Value,
            Body: draft.Body,
            UpdateOnly: updateOnly,
            Number: number);
    }

    /// <summary>Both label payloads have the same stored JSON, so the action type and not the data chooses the payload.</summary>
    private sealed record LabelsDto(string Repository, TargetDto Target, string[] Labels)
    {
        public static LabelsDto From(AddLabelsPayload payload) =>
            new(payload.Repository.ToString(), TargetDto.From(payload.Target), [.. payload.Labels.Select(label => label.Value)]);

        public static LabelsDto From(RemoveLabelsPayload payload) =>
            new(payload.Repository.ToString(), TargetDto.From(payload.Target), [.. payload.Labels.Select(label => label.Value)]);

        public AddLabelsPayload ToAddLabels(string key) =>
            new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), [.. Labels.Select(WritableLabel.Parse)]);

        public RemoveLabelsPayload ToRemoveLabels(string key) =>
            new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), [.. Labels.Select(WritableLabel.Parse)]);
    }

    private sealed record CommentDto(string Repository, TargetDto Target, string Body)
    {
        public static CommentDto From(PostCommentPayload payload) =>
            new(payload.Repository.ToString(), TargetDto.From(payload.Target), payload.Body);

        public PostCommentPayload ToPayload(string key) => new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), Body);
    }

    /// <summary>
    /// Label holds the name of the label.
    /// The constructor of the payload refuses agent without the approving comment, or for a finding, again on every read.
    /// A row written before findings were filed has no finding member.
    /// </summary>
    private sealed record CreateIssueDto(
        string Repository, string Title, string Goal, string AcceptanceCriteria, string Kind, string? Area, string? OutOfScope,
        int? Parent, string[] DependsOnKeys, string Label, long? ApprovedByCommentId, long? ReplacesTask,
        long? Finding = null)
    {
        public static CreateIssueDto From(CreateIssuePayload payload) => new(
            Repository: payload.Repository.ToString(),
            Title: payload.Body.Title.Value,
            Goal: payload.Body.Goal,
            AcceptanceCriteria: payload.Body.AcceptanceCriteria,
            Kind: TaskKindNames.Name(payload.Body.Kind),
            Area: payload.Body.Area,
            OutOfScope: payload.Body.OutOfScope,
            Parent: payload.Parent?.Value,
            DependsOnKeys: [.. payload.DependsOnKeys],
            Label: payload.Label.LabelName,
            ApprovedByCommentId: payload.ApprovedByCommentId,
            ReplacesTask: payload.ReplacesTask?.Value,
            Finding: payload.Finding?.Value);

        public CreateIssuePayload ToPayload(string key) => new(
            Repository: RepositoryId.Parse(Repository),
            Body: new IssueBody(
                Title: TaskTitle.Parse(Title),
                Goal: Goal,
                AcceptanceCriteria: AcceptanceCriteria,
                Kind: TaskKindNames.TryParse(Kind, out var kind)
                    ? kind
                    : throw new StoredDataException(table: Table, key: key, reason: $"its payload kind '{Kind}' is unknown"),
                Area: Area,
                OutOfScope: OutOfScope),
            Parent: Parent is { } parent ? new IssueNumber(parent) : null,
            DependsOnKeys: DependsOnKeys,
            Label: LabelKindOf(key),
            ApprovedByCommentId: ApprovedByCommentId,
            ReplacesTask: ReplacesTask is { } task ? new TaskKey(task) : null,
            Finding: Finding is { } finding ? new FindingKey(finding) : null);

        private IssueLabelKind LabelKindOf(string key)
        {
            foreach (var kind in Enum.GetValues<IssueLabelKind>())
            {
                if (kind.LabelName == Label)
                {
                    return kind;
                }
            }

            throw new StoredDataException(table: Table, key: key, reason: $"its payload label '{Label}' is unknown");
        }
    }

    private sealed record CloseIssueDto(string Repository, int Number, string Comment)
    {
        public static CloseIssueDto From(CloseIssuePayload payload) => new(
            Repository: payload.Repository.ToString(), Number: payload.Number.Value, Comment: payload.Comment);

        public CloseIssuePayload ToPayload() => new(
            Repository: RepositoryId.Parse(Repository), Number: new IssueNumber(Number), Comment: Comment);
    }

    private sealed record TargetDto(int? IssueNumber, string? PullRequestHead)
    {
        public static TargetDto From(IssueTarget target) => new(target.IssueNumber, target.PullRequestHead?.Value);

        public IssueTarget ToIssueTarget(string key) => (IssueNumber, PullRequestHead) switch
        {
            ({ } number, null) => IssueTarget.Issue(number),
            (null, { } head) => IssueTarget.PullRequestFor(AgentBranch.Parse(head)),
            _ => throw new StoredDataException(
                table: Table, key: key, reason: "its payload target must name an issue number or a pull request head, not both"),
        };
    }
}
