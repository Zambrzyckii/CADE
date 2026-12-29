using System.Text.Json;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Adapters.Postgres.Outbox.Payloads;

public sealed class OutboxPayloadCodecTests
{
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string Key = "key-1";

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly AgentBranch Branch = AgentBranch.Parse("agent/fix-login-page");
    private static readonly RepositoryItemId Item = new(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));

    private static readonly PullRequestDraft Draft = new(
        Repository, Branch, BranchName.Parse("main"), TaskTitle.Parse("Fix the login page"), "a\n| b |");

    private static readonly PushBranchPayload Push = new(
        Repository: Repository,
        Workspace: WorkspaceLocation.Parse("/data/workspaces/t1"),
        Branch: Branch,
        BaseCommit: CommitId.Parse(BaseSha),
        Commit: CommitId.Parse(HeadSha),
        Mode: PushMode.Force);

    private static readonly CreateIssuePayload NewIssue = new(
        Repository: Repository,
        Body: new IssueBody(TaskTitle.Parse("Fix the login page"), "Goal.", "- Done.", TaskKind.Fix, "Login", "Styles"),
        Parent: new IssueNumber(3),
        DependsOnKeys: ["key-0"],
        Label: IssueLabelKind.Proposed,
        ApprovedByCommentId: 7,
        ReplacesTask: new TaskKey(8),
        Finding: new FindingKey(9));

    private static readonly string NewIssueJson = """
        {"repository":"acme/widgets","title":"Fix the login page","goal":"Goal.","acceptanceCriteria":"- Done.",
        "kind":"fix","area":"Login","outOfScope":"Styles","parent":3,"dependsOnKeys":["key-0"],
        "label":"agent:proposed","approvedByCommentId":7,"replacesTask":8,"finding":9}
        """.ReplaceLineEndings("");

    private static readonly (OutboxActionType Type, object Payload, string Json)[] StoredPayloads =
    [
        (OutboxActionType.PushBranch, Push, PushJson(fastForwardOnly: "false")),
        (OutboxActionType.PushBranch, Push with { Mode = PushMode.FastForward }, PushJson(fastForwardOnly: "true")),
        (OutboxActionType.OpenPullRequest, new OpenPullRequestPayload(Draft), DraftJson(updateOnly: "false", number: "null")),
        (OutboxActionType.OpenPullRequest, new UpdatePullRequestPayload(Draft, 7), DraftJson(updateOnly: "true", number: "7")),
        (OutboxActionType.AddLabels, new AddLabelsPayload(Repository, IssueTarget.Issue(12), [WritableLabel.Routine]),
            """{"repository":"acme/widgets","target":{"issueNumber":12,"pullRequestHead":null},"labels":["agent:routine"]}"""),
        (OutboxActionType.RemoveLabels, new RemoveLabelsPayload(Repository, IssueTarget.Issue(12), [WritableLabel.Routine]),
            """{"repository":"acme/widgets","target":{"issueNumber":12,"pullRequestHead":null},"labels":["agent:routine"]}"""),
        (OutboxActionType.PostComment, new PostCommentPayload(Repository, IssueTarget.PullRequestFor(Branch), "Look."),
            """{"repository":"acme/widgets","target":{"issueNumber":null,"pullRequestHead":"agent/fix-login-page"},"body":"Look."}"""),
        (OutboxActionType.CreateIssue, NewIssue, NewIssueJson),
        (OutboxActionType.CloseIssue, new CloseIssuePayload(Repository, new IssueNumber(12), "Done."),
            """{"repository":"acme/widgets","number":12,"comment":"Done."}"""),
        (OutboxActionType.PostCommand,
            new PostCommandPayload(Repository, new IssueNumber(12), OwnerCommandKind.Fix, "/fix Rename it."),
            """{"repository":"acme/widgets","number":12,"kind":"fix","text":"/fix Rename it."}"""),
        (OutboxActionType.CloseIssueSilently, new CloseIssueSilentlyPayload(Item),
            """{"repository":"Acme/Widgets","number":12}"""),
        (OutboxActionType.MergePullRequest, new MergePullRequestPayload(Item, CommitId.Parse(HeadSha), "release/2.0"),
            $$"""{"repository":"Acme/Widgets","number":12,"head":"{{HeadSha}}","baseBranch":"release/2.0"}"""),
        (OutboxActionType.ClosePullRequest, new ClosePullRequestPayload(Item), """{"repository":"Acme/Widgets","number":12}"""),
        (OutboxActionType.PostOwnerComment, new PostOwnerCommentPayload(Item, "Looks good.\nShip it."),
            """{"repository":"Acme/Widgets","number":12,"text":"Looks good.\nShip it."}"""),
        (OutboxActionType.ChangeLabels, new ChangeLabelsPayload(Item, [OwnerLabel.Parse("Bug")], [OwnerLabel.Parse("ui/old")]),
            """{"repository":"Acme/Widgets","number":12,"add":["Bug"],"remove":["ui/old"]}"""),
        (OutboxActionType.StartIssue, new StartIssuePayload(Item), """{"repository":"Acme/Widgets","number":12}"""),
    ];

    [Fact]
    public void Every_payload_is_stored_in_its_format_and_reads_back()
    {
        var types = typeof(PushBranchPayload).Assembly.GetTypes()
            .Where(type => !type.IsNested && type.Name.EndsWith("Payload", StringComparison.Ordinal))
            .ToHashSet();

        Assert.Equal(types, StoredPayloads.Select(stored => stored.Payload.GetType()).ToHashSet());
        Assert.All(StoredPayloads, stored =>
        {
            Assert.Equal(stored.Json, OutboxPayloadCodec.Serialize(stored.Payload));

            var read = OutboxPayloadCodec.Deserialize(Key, stored.Type, stored.Json);

            Assert.IsType(stored.Payload.GetType(), read);
            Assert.Equivalent(stored.Payload, read, strict: true);
        });
    }

    [Fact]
    public void Push_payload_round_trips()
    {
        var payload = new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse("/data/workspaces/t1"),
            Branch: Branch,
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.Force);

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
        var payload = new UpdatePullRequestPayload(draft, 7);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"updateOnly\":true", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, json));
    }

    [Fact]
    public void Pull_request_payload_without_update_only_reads_as_create()
    {
        var json = "{\"repository\":\"acme/widgets\",\"head\":\"agent/fix-login-page\",\"base\":\"main\","
            + "\"title\":\"Fix the login page\",\"body\":\"body\"}";

        Assert.IsType<OpenPullRequestPayload>(
            OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, json));
    }

    [Fact]
    public void Both_pull_request_payloads_round_trip()
    {
        var draft = new PullRequestDraft(
            Repository, Branch, BranchName.Parse("main"), TaskTitle.Parse("Fix the login page"), "body");
        const string fields = "{\"repository\":\"acme/widgets\",\"head\":\"agent/fix-login-page\",\"base\":\"main\","
            + "\"title\":\"Fix the login page\",\"body\":\"body\"";
        var open = new OpenPullRequestPayload(draft);
        var update = new UpdatePullRequestPayload(draft, 7);

        var openJson = OutboxPayloadCodec.Serialize(open);
        var updateJson = OutboxPayloadCodec.Serialize(update);

        Assert.Equal(fields + ",\"updateOnly\":false,\"number\":null}", openJson);
        Assert.Equal(fields + ",\"updateOnly\":true,\"number\":7}", updateJson);
        Assert.Equal(open, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, openJson));
        Assert.Equal(update, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.OpenPullRequest, updateJson));
    }

    [Fact]
    public void Comment_payload_with_a_pull_request_target_round_trips()
    {
        var payload = new PostCommentPayload(Repository, IssueTarget.PullRequestFor(Branch), "Needs a human.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PostComment, json));
    }

    [Fact]
    public void A_command_round_trips()
    {
        var payload = new PostCommandPayload(Repository, new IssueNumber(12), OwnerCommandKind.Fix, "/fix Rename the method.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"kind\":\"fix\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PostCommand, json));
    }

    [Fact]
    public void Silent_close_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new CloseIssueSilentlyPayload(item);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"repository\":\"Acme/Widgets\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.CloseIssueSilently, json));
    }

    [Fact]
    public void Merge_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new MergePullRequestPayload(item, CommitId.Parse(HeadSha), "release/2.0");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains($"\"head\":\"{HeadSha}\"", json);
        Assert.Contains("\"baseBranch\":\"release/2.0\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.MergePullRequest, json));
    }

    [Fact]
    public void Close_pull_request_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new ClosePullRequestPayload(item);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"repository\":\"Acme/Widgets\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.ClosePullRequest, json));
    }

    [Fact]
    public void Owner_comment_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new PostOwnerCommentPayload(item, "Looks good.\nShip it.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"repository\":\"Acme/Widgets\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PostOwnerComment, json));
    }

    [Fact]
    public void Change_labels_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new ChangeLabelsPayload(
            Item: item, Add: [OwnerLabel.Parse("Bug")], Remove: [OwnerLabel.Parse("trial/needs look")]);

        var json = OutboxPayloadCodec.Serialize(payload);

        var read = Assert.IsType<ChangeLabelsPayload>(OutboxPayloadCodec.Deserialize(Key, OutboxActionType.ChangeLabels, json));
        Assert.Equal(payload.Item, read.Item);
        Assert.Equal(payload.Add, read.Add);
        Assert.Equal(payload.Remove, read.Remove);
    }

    [Fact]
    public void Start_issue_payload_round_trips()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(12));
        var payload = new StartIssuePayload(item);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"repository\":\"Acme/Widgets\"", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.StartIssue, json));
    }

    [Fact]
    public void Nul_in_a_payload_is_replaced_on_write()
    {
        var payload = new PostCommentPayload(Repository, IssueTarget.Issue(12), "Needs a\0 human.");

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.DoesNotContain("\\u0000", json);
        var read = Assert.IsType<PostCommentPayload>(OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PostComment, json));
        Assert.Equal("Needs a\uFFFD human.", read.Body);
    }

    [Fact]
    public void Remove_labels_payload_round_trips()
    {
        var payload = new RemoveLabelsPayload(
            Repository, IssueTarget.Issue(12), [WritableLabel.NeedsSpec, WritableLabel.AwaitingOwner]);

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

        Assert.Equal(PushMode.Force, read.Mode);
    }

    [Fact]
    public void Fast_forward_push_payload_round_trips()
    {
        var payload = new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse("/data/workspaces/t1"),
            Branch: Branch,
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.FastForward);

        var json = OutboxPayloadCodec.Serialize(payload);

        Assert.Contains("\"fastForwardOnly\":true", json);
        Assert.Equal(payload, OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, json));
    }

    [Theory]
    [InlineData("true", PushMode.FastForward)]
    [InlineData("false", PushMode.Force)]
    public void Stored_fast_forward_flag_reads_as_the_mode(string fastForwardOnly, PushMode mode)
    {
        var json = "{\"repository\":\"acme/widgets\",\"workspace\":\"/w\",\"branch\":\"agent/fix-login-page\","
            + "\"baseCommit\":\"" + BaseSha + "\",\"commit\":\"" + HeadSha + "\",\"fastForwardOnly\":" + fastForwardOnly + "}";

        var read = Assert.IsType<PushBranchPayload>(OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, json));

        Assert.Equal(mode, read.Mode);
    }

    [Fact]
    public void Start_label_is_refused_on_read()
    {
        var json =
            "{\"repository\":\"acme/widgets\",\"target\":{\"issueNumber\":1,\"pullRequestHead\":null},\"labels\":[\"agent\"]}";

        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.AddLabels, json));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
        Assert.Equal(
            "The outbox_actions row key-1 cannot be read, its payload is invalid: "
            + "Label 'agent' is invalid, it is not one CADE writes.",
            error.Message);
    }

    [Fact]
    public void Start_label_of_a_label_change_is_refused_on_read()
    {
        var json = "{\"repository\":\"acme/widgets\",\"number\":1,\"add\":[\"agent\"],\"remove\":[]}";

        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.ChangeLabels, json));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
        Assert.Equal(
            "The outbox_actions row key-1 cannot be read, its payload is invalid: "
            + "Label 'agent' is invalid, it must be 1 to 50 characters with no control character, no line break and no space "
            + "at either end, neither a single dot nor two dots, and no label of CADE.",
            error.Message);
    }

    [Fact]
    public void Tampered_branch_is_rejected_on_read()
    {
        var json = OutboxPayloadCodec.Serialize(new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse("/data/workspaces/t1"),
            Branch: Branch,
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.Force));
        var tampered = json.Replace("agent/fix-login-page", "main", StringComparison.Ordinal);

        var error = Assert.Throws<StoredDataException>(
            () => OutboxPayloadCodec.Deserialize(Key, OutboxActionType.PushBranch, tampered));

        Assert.Equal("outbox_actions", error.Table);
        Assert.Equal(Key, error.Key);
    }

    [Theory]
    [InlineData(
        OutboxActionType.PushBranch,
        "{\"repository\":\"acme/widgets\",\"workspace\":\"/w\",\"baseCommit\":\"" + BaseSha
        + "\",\"commit\":\"" + HeadSha + "\"}")]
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

    private static string PushJson(string fastForwardOnly) => $$"""
        {"repository":"acme/widgets","workspace":"/data/workspaces/t1","branch":"agent/fix-login-page",
        "baseCommit":"{{BaseSha}}","commit":"{{HeadSha}}","fastForwardOnly":{{fastForwardOnly}}}
        """.ReplaceLineEndings("");

    private static string DraftJson(string updateOnly, string number) => $$"""
        {"repository":"acme/widgets","head":"agent/fix-login-page","base":"main","title":"Fix the login page",
        "body":"a\n| b |","updateOnly":{{updateOnly}},"number":{{number}}}
        """.ReplaceLineEndings("");
}
