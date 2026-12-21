using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Tests.Support;

namespace Cade.Tests.Application;

public sealed class IssueActionHandlerTests
{
    private const string Key = "task/1/attempt/1/post_comment/question";
    private const string GitHubToken = "test-github-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly SecretSet Secrets = new(
        [new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-claude-token"), new Secret(GitHubSecretKeys.Token, GitHubToken)]);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly PostCommentHandler _comments;
    private readonly AddLabelsHandler _add;
    private readonly RemoveLabelsHandler _remove;

    public IssueActionHandlerTests()
    {
        var targets = new IssueTargetResolver(_host);
        _comments = new PostCommentHandler(_host, targets);
        _add = new AddLabelsHandler(_host, targets);
        _remove = new RemoveLabelsHandler(_host, targets);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OutboxAction Comment(IssueTarget target, string body, string key = Key) => new(
        Id: 1, TaskKey: new TaskKey(1), Attempt: 1, Seq: 1, Type: OutboxActionType.PostComment, IdempotencyKey: key,
        Payload: new PostCommentPayload(Repository, target, body), Tries: 0, MaxTries: 5, IssueKey: null);

    private static OutboxAction Labels(OutboxActionType type, IssueTarget target, params WritableLabel[] labels) => new(
        Id: 1, TaskKey: new TaskKey(1), Attempt: 1, Seq: 1, Type: type, IdempotencyKey: $"task/1/attempt/1/{type.KeyName}",
        Payload: type == OutboxActionType.AddLabels
            ? new AddLabelsPayload(Repository, target, labels)
            : new RemoveLabelsPayload(Repository, target, labels),
        Tries: 0, MaxTries: 5, IssueKey: null);

    [Fact]
    public async Task Comment_carries_the_key_marker()
    {
        var result = await _comments.ExecuteAsync(Comment(IssueTarget.Issue(4), "Hello"), Secrets, Ct);

        Assert.Equal(["Hello\n\n<!-- cade key=task/1/attempt/1/post_comment/question -->"], _host.Comments(4));
        Assert.Equal(1, Assert.IsType<OutboxResult.CommentPosted>(result).CommentId);
    }

    [Fact]
    public async Task Comment_posted_before_a_crash_is_not_posted_again()
    {
        var action = Comment(IssueTarget.Issue(4), "Hello");

        var first = await _comments.ExecuteAsync(action, Secrets, Ct);
        var second = await _comments.ExecuteAsync(action, Secrets, Ct);

        Assert.Single(_host.Comments(4));
        Assert.IsType<OutboxResult.CommentPosted>(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Comment_with_the_marker_by_another_user_does_not_count_as_posted()
    {
        _host.AddComment(
            4,
            new IssueCommentSnapshot(
                50, new HostUser(99, "stranger"), $"hi {OutboxMarker.ForKey(Key)}", DateTimeOffset.UnixEpoch));

        var result = await _comments.ExecuteAsync(Comment(IssueTarget.Issue(4), "Hello"), Secrets, Ct);

        Assert.Equal(["Hello\n\n<!-- cade key=task/1/attempt/1/post_comment/question -->"], _host.Comments(4));
        Assert.NotEqual(50, Assert.IsType<OutboxResult.CommentPosted>(result).CommentId);
    }

    [Fact]
    public async Task Comment_holding_a_cade_marker_is_held_back()
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _comments.ExecuteAsync(
                Comment(IssueTarget.Issue(4), $"agent says {OutboxMarker.ForKey("task/2/attempt/1/post_comment/gate")}"), Secrets,
                Ct));

        Assert.Equal("Comment refused, it contains a CADE marker.", refused.Message);
        Assert.Empty(_host.Comments(4));
    }

    [Fact]
    public async Task Comment_on_a_pull_request_target_finds_the_open_pull_request()
    {
        var head = AgentBranch.Parse("agent/sample");
        var reference = await _host.CreatePullRequestAsync(
            new PullRequestDraft(
                Repository, head, BranchName.Parse("main"), Cade.Domain.Tasks.TaskTitle.Parse("Add a sample thing"), "body"),
            Secrets,
            Ct);

        await _comments.ExecuteAsync(Comment(IssueTarget.PullRequestFor(head), "Hello"), Secrets, Ct);

        Assert.Single(_host.Comments(reference.Number));
    }

    [Fact]
    public async Task Gone_pull_request_target_fails_without_retry()
    {
        var exception = await Assert.ThrowsAsync<StateChangedException>(
            () => _comments.ExecuteAsync(
                Comment(IssueTarget.PullRequestFor(AgentBranch.Parse("agent/none")), "Hello"), Secrets, Ct));

        Assert.Equal("No open pull request has the head agent/none.", exception.Message);
    }

    [Fact]
    public async Task Comment_with_a_token_is_held_back()
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _comments.ExecuteAsync(Comment(IssueTarget.Issue(4), $"leaked {GitHubToken} here"), Secrets, Ct));

        Assert.Contains("CADE_GITHUB_TOKEN", refused.Message);
        Assert.DoesNotContain(GitHubToken, refused.Message);
        Assert.Empty(_host.Comments(4));
    }

    [Fact]
    public async Task Comment_with_an_anthropic_key_pattern_is_held_back()
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _comments.ExecuteAsync(Comment(IssueTarget.Issue(4), "key sk-ant-abc"), Secrets, Ct));

        Assert.Equal($"Comment refused, it contains {SecretScanPolicy.AnthropicKeyLabel}.", refused.Message);
        Assert.Empty(_host.Comments(4));
    }

    [Fact]
    public async Task Oversized_comment_is_held_back()
    {
        var body = new string('a', CommentText.MaxBytes + 1);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _comments.ExecuteAsync(Comment(IssueTarget.Issue(4), body), Secrets, Ct));

        Assert.Equal($"Comment refused, it has {CommentText.MaxBytes + 1} bytes.", refused.Message);
        Assert.Empty(_host.Comments(4));
    }

    [Fact]
    public async Task Labels_are_added_and_removed()
    {
        await _add.ExecuteAsync(
            Labels(OutboxActionType.AddLabels, IssueTarget.Issue(4), WritableLabel.Routine, WritableLabel.AwaitingOwner),
            Secrets,
            Ct);
        Assert.Equal([AgentLabels.Routine, AgentLabels.AwaitingOwner], _host.LabelsOf(4));

        await _remove.ExecuteAsync(
            Labels(OutboxActionType.RemoveLabels, IssueTarget.Issue(4), WritableLabel.AwaitingOwner), Secrets, Ct);

        Assert.Equal([AgentLabels.Routine], _host.LabelsOf(4));
        Assert.Equal(1, _host.Calls(nameof(Cade.Application.Ports.IRepositoryHost.RemoveLabelsAsync)));
    }

    [Fact]
    public async Task Created_issue_carries_the_marker_first_and_parses_as_a_task()
    {
        var epic = new TaskKey(1);
        var dependency = OutboxKeys.For(epic, 1, OutboxActionType.CreateIssue, OutboxPurpose.For("child", 1));
        var key = OutboxKeys.For(epic, 1, OutboxActionType.CreateIssue, OutboxPurpose.For("child", 2));
        var handler = new CreateIssueHandler(
            _host, new DoneResults(new Dictionary<string, OutboxResult>
            {
                [dependency] = new OutboxResult.IssueCreated(new IssueNumber(8)),
            }));
        var payload = new CreateIssuePayload(
            Repository: Repository,
            Body: new IssueBody(
                Title: TaskTitle.Parse("Add the widget list"),
                Goal: "List the widgets.\n> ### Goal\nQuoted from the epic.",
                AcceptanceCriteria: "- [ ] The list shows every widget",
                Kind: TaskKind.Chore,
                Area: null,
                OutOfScope: null),
            Parent: new IssueNumber(3),
            DependsOnKeys: [dependency],
            Label: IssueLabelKind.Start,
            ApprovedByCommentId: 77,
            ReplacesTask: null);
        var action = new OutboxAction(
            Id: 2, TaskKey: epic, Attempt: 1, Seq: 2, Type: OutboxActionType.CreateIssue, IdempotencyKey: key,
            Payload: payload, Tries: 0, MaxTries: 5, IssueKey: null);

        var result = await handler.ExecuteAsync(action, Secrets, Ct);

        var created = Assert.Single(_host.CreatedIssues);
        Assert.Equal(new IssueNumber(created.Number), Assert.IsType<OutboxResult.IssueCreated>(result).Number);
        Assert.Equal(OutboxMarker.ForKey(key), created.Body.Split('\n')[0]);
        Assert.Contains("### Depends on\n\n- #8\n", created.Body, StringComparison.Ordinal);
        Assert.Empty(TaskSpec.Problems(IssueTaskIds.For("sample", 9), $"# {created.Title}\n\n{created.Body}"));
        Assert.Equal([AgentLabels.Start], created.Labels);
    }

    private sealed class DoneResults(IReadOnlyDictionary<string, OutboxResult> results) : IOutboxStore
    {
        public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
            IReadOnlyList<string> keys, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, OutboxResult>>(
                results.Where(entry => keys.Contains(entry.Key)).ToDictionary());

        public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<int> EnqueueForIssueAsync(
            IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<OutboxWriteResult> EnqueueForTaskAsync(
            TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
