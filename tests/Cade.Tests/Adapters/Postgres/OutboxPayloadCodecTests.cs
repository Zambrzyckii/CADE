using System.Text.Json;
using Cade.Adapters.Postgres;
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

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly AgentBranch Branch = AgentBranch.Parse("agent/fix-login-page");

    [Fact]
    public void Push_payload_round_trips()
    {
        var payload = new PushBranchPayload(
            Repository, WorkspaceLocation.Parse("/data/workspaces/t1"), Branch, CommitId.Parse(BaseSha), CommitId.Parse(HeadSha));

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"workspace\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(OutboxActionType.PushBranch, json));
    }

    [Fact]
    public void Open_pull_request_payload_round_trips()
    {
        var draft = new PullRequestDraft(
            Repository, Branch, BranchName.Parse("main"), TaskTitle.Parse("Fix the login page"), "a\n| b |");
        var payload = new OpenPullRequestPayload(draft);

        var json = OutboxPayloadCodec.Serialize(payload);

        var read = Assert.IsType<OpenPullRequestPayload>(OutboxPayloadCodec.Deserialize(OutboxActionType.OpenPullRequest, json));
        Assert.Equal("a\n| b |", read.Draft.Body);
        Assert.Equal(payload, read);
    }

    [Fact]
    public void Comment_payload_with_a_pull_request_target_round_trips()
    {
        var payload = new PostCommentPayload(Repository, IssueTarget.PullRequestFor(Branch), "Needs a human.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(OutboxActionType.PostComment, json));
    }

    [Fact]
    public void Tampered_branch_is_rejected_on_read()
    {
        var json = OutboxPayloadCodec.Serialize(new PushBranchPayload(
            Repository, WorkspaceLocation.Parse("/data/workspaces/t1"), Branch, CommitId.Parse(BaseSha), CommitId.Parse(HeadSha)));
        var tampered = json.Replace("agent/fix-login-page", "main", StringComparison.Ordinal);

        Assert.Throws<InvalidInputException>(() => OutboxPayloadCodec.Deserialize(OutboxActionType.PushBranch, tampered));
    }

    [Theory]
    [InlineData(OutboxActionType.PushBranch, "{\"repository\":\"acme/widgets\",\"workspace\":\"/w\",\"baseCommit\":\"" + BaseSha + "\",\"commit\":\"" + HeadSha + "\"}")]
    [InlineData(OutboxActionType.PostComment, "{\"repository\":\"acme/widgets\",\"body\":\"text\"}")]
    [InlineData(OutboxActionType.AddLabels, "{\"repository\":\"acme/widgets\",\"target\":{\"issueNumber\":1}}")]
    public void Missing_field_is_rejected_on_read(OutboxActionType type, string json)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OutboxPayloadCodec.Deserialize(type, json));

        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact]
    public void Null_document_throws()
    {
        Assert.Throws<InvalidOperationException>(() => OutboxPayloadCodec.Deserialize(OutboxActionType.PushBranch, "null"));
    }

    [Fact]
    public void Unknown_payload_type_throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OutboxPayloadCodec.Serialize(new object()));

        Assert.Contains("System.Object", ex.Message);
    }
}
