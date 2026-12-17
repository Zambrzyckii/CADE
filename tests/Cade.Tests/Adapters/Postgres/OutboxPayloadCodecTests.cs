using System.Text.Json;
using Cade.Adapters.Postgres.Outbox;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Adapters.Postgres;

public sealed class OutboxPayloadCodecTests
{
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string Key = "key-1";

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly AgentBranch Branch = AgentBranch.Parse("agent/fix-login-page");

    [Fact]
    public void Push_payload_round_trips()
    {
        var payload = new PushBranchPayload(
            Repository, WorkspaceLocation.Parse("/data/workspaces/t1"), Branch, CommitId.Parse(BaseSha), CommitId.Parse(HeadSha));

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"workspace\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, json));
    }

    [Fact]
    public void Open_pull_request_payload_round_trips()
    {
        var draft = new PullRequestDraft(
            Repository, Branch, BranchName.Parse("main"), TaskTitle.Parse("Fix the login page"), "a\n| b |");
        var payload = new OpenPullRequestPayload(draft);

        var json = OutboxPayloadCodec.Serialize(payload);

        var read = Assert.IsType<OpenPullRequestPayload>(
            OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, json));
        Assert.Equal("a\n| b |", read.Draft.Body);
        Assert.Equal(payload, read);
    }

    [Fact]
    public void Update_only_pull_request_payload_round_trips()
    {
        var draft = new PullRequestDraft(
            Repository, Branch, BranchName.Parse("main"), TaskTitle.Parse("Fix the login page"), "body");
        var payload = new OpenPullRequestPayload(draft, true, 7);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"updateOnly\":true", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, json));
    }

    [Fact]
    public void Pull_request_payload_without_update_only_reads_as_create()
    {
        var json = "{\"repository\":\"acme/widgets\",\"head\":\"agent/fix-login-page\",\"base\":\"main\","
            + "\"title\":\"Fix the login page\",\"body\":\"body\"}";

        var read = Assert.IsType<OpenPullRequestPayload>(
            OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, json));

        Assert.False(read.UpdateOnly);
        Assert.Null(read.Number);
    }

    [Fact]
    public void Comment_payload_with_a_pull_request_target_round_trips()
    {
        var payload = new PostCommentPayload(Repository, IssueTarget.PullRequestFor(Branch), "Needs a human.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PostComment, json));
    }

    [Fact]
    public void Remove_labels_payload_round_trips()
    {
        var payload = new RemoveLabelsPayload(
            Repository, IssueTarget.Issue(12), [AgentLabels.NeedsSpec, AgentLabels.AwaitingOwner]);

        var json = OutboxPayloadCodec.Serialize(payload);

        var read = Assert.IsType<RemoveLabelsPayload>(OutboxPayloadCodec.Deserialize(Key, OutboxActionType.RemoveLabels, json));
        Assert.Equal(payload.Labels, read.Labels);
        Assert.Equal(payload.Target, read.Target);
        Assert.Equal(payload.Repository, read.Repository);
    }

    [Fact]
    public void Push_payload_without_fast_forward_reads_as_force()
    {
        var json = "{\"repository\":\"acme/widgets\",\"workspace\":\"/w\",\"branch\":\"agent/fix-login-page\","
            + "\"baseCommit\":\"" + BaseSha + "\",\"commit\":\"" + HeadSha + "\"}";

        var read = Assert.IsType<PushBranchPayload>(OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, json));

        Assert.False(read.FastForwardOnly);
    }

    [Fact]
    public void Fast_forward_push_payload_round_trips()
    {
        var payload = new PushBranchPayload(
            Repository, WorkspaceLocation.Parse("/data/workspaces/t1"), Branch, CommitId.Parse(BaseSha), CommitId.Parse(HeadSha), true);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"fastForwardOnly\":true", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, json));
    }

    [Fact]
    public void Start_label_is_refused_on_read()
    {
        var json = "{\"repository\":\"acme/widgets\",\"target\":{\"issueNumber\":1,\"pullRequestHead\":null},\"labels\":[\"agent\"]}";

        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.AddLabels, json));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
        Assert.Equal(
            "The outbox_actions row key-1 cannot be read, its payload label 'agent' is not one CADE writes.", error.Message);
    }

    [Fact]
    public void Tampered_branch_is_rejected_on_read()
    {
        var json = OutboxPayloadCodec.Serialize(new PushBranchPayload(
            Repository, WorkspaceLocation.Parse("/data/workspaces/t1"), Branch, CommitId.Parse(BaseSha), CommitId.Parse(HeadSha)));
        var tampered = json.Replace("agent/fix-login-page", "main", StringComparison.Ordinal);

        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, tampered));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
    }

    [Theory]
    [InlineData(OutboxActionType.PushBranch, "{\"repository\":\"acme/widgets\",\"workspace\":\"/w\",\"baseCommit\":\"" + BaseSha + "\",\"commit\":\"" + HeadSha + "\"}")]
    [InlineData(OutboxActionType.PostComment, "{\"repository\":\"acme/widgets\",\"body\":\"text\"}")]
    [InlineData(OutboxActionType.AddLabels, "{\"repository\":\"acme/widgets\",\"target\":{\"issueNumber\":1}}")]
    public void Missing_field_is_rejected_on_read(OutboxActionType type, string json)
    {
        var ex = Assert.Throws<StoredDataException>(() => OutboxPayloadCodec.Deserialize(Key, type, json));

        Assert.Equal("outbox_actions", ex.Table);
        Assert.Equal(Key, ex.Key);
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact]
    public void Null_document_throws()
    {
        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, "null"));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
    }

    [Fact]
    public void Unknown_payload_type_throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OutboxPayloadCodec.Serialize(new object()));

        Assert.Contains("System.Object", ex.Message);
    }
}
