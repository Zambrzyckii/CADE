using System.Text.Json;
using Cade.Adapters.GitHub;
using Cade.Adapters.GitHub.Items;
using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub.Items;

public sealed class GitHubItemWriteTests : IAsyncLifetime
{
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string PullPath = "/repos/acme/widgets/pulls/7";
    private const string MergePath = $"{PullPath}/merge";
    private const string IssuePath = "/repos/acme/widgets/issues/5";
    private const string SlashedName = "trial/needs 100%";

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");

    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, "test-github-token")]);

    private StubGitHubServer _server = null!;
    private GitHubItemHost _host = null!;

    public ValueTask InitializeAsync()
    {
        _server = StubGitHubServer.Start();
        _host = new GitHubItemHost(Options.Create(new GitHubOptions { ApiBaseUrl = _server.BaseAddress.ToString() }));
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task A_merge_sends_the_head_and_asks_for_a_merge_commit()
    {
        _server.Answer("PUT", MergePath, 200, """{"merged":true,"message":"Pull Request successfully merged"}""");

        await MergeAsync();

        var request = Assert.Single(_server.Requests);
        Assert.Equal("PUT", request.Method);
        Assert.Equal(MergePath, request.Path);
        Assert.Equal(HeadSha, FieldOf(request, "sha"));
        Assert.Equal("merge", FieldOf(request, "merge_method"));
    }

    [Theory]
    [InlineData(405)]
    [InlineData(409)]
    public async Task A_merge_that_GitHub_refuses_is_a_changed_state(int status)
    {
        _server.Answer("PUT", MergePath, status, """{"message":"Head branch was modified"}""");

        var refusal = await Assert.ThrowsAsync<StateChangedException>(MergeAsync);

        Assert.Contains("Head branch was modified", refusal.Message);
    }

    [Fact]
    public async Task An_answer_that_did_not_merge_is_a_changed_state()
    {
        _server.Answer("PUT", MergePath, 200, """{"merged":false,"message":"The merge did not happen"}""");

        var refusal = await Assert.ThrowsAsync<StateChangedException>(MergeAsync);

        Assert.Equal("The merge did not happen", refusal.Message);
    }

    [Fact]
    public async Task A_close_sends_the_state_closed()
    {
        _server.Answer("PATCH", PullPath, 200, """{"number":7,"state":"closed"}""");

        await _host.ClosePullRequestAsync(Item(7), Secrets, TestContext.Current.CancellationToken);

        var request = Assert.Single(_server.Requests);
        Assert.Equal("PATCH", request.Method);
        Assert.Equal("closed", FieldOf(request, "state"));
    }

    [Fact]
    public async Task A_label_name_is_escaped_in_the_address()
    {
        _server.Answer("DELETE", $"{IssuePath}/labels/{SlashedName}", 200, "[]");
        _server.Answer("GET", IssuePath, 200, """{"number":5,"state":"open","labels":[]}""");

        await RemoveAsync(SlashedName);

        var removal = Assert.Single(_server.Requests, request => request.Method == "DELETE");
        Assert.EndsWith("/issues/5/labels/trial%2Fneeds%20100%25", removal.RawTarget);
    }

    [Fact]
    public async Task A_label_that_stays_after_its_removal_is_a_changed_state()
    {
        _server.Answer("DELETE", $"{IssuePath}/labels/bug", 200, "[]");
        _server.Answer("GET", IssuePath, 200, """{"number":5,"state":"open","labels":[{"name":"bug"}]}""");

        var refusal = await Assert.ThrowsAsync<StateChangedException>(() => RemoveAsync("bug"));

        Assert.Equal("GitHub kept the label 'bug' on acme/widgets#5.", refusal.Message);
    }

    [Fact]
    public async Task The_start_label_is_the_word_of_AgentLabels()
    {
        _server.Answer("POST", $"{IssuePath}/labels", 200, "[]");

        await _host.AddStartLabelAsync(Item(5), Secrets, TestContext.Current.CancellationToken);

        var request = Assert.Single(_server.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal($"{IssuePath}/labels", request.Path);
        Assert.Contains($"\"{AgentLabels.Start}\"", request.Body);
    }

    private static RepositoryItemId Item(int number) => new(Repository, new IssueNumber(number));

    private static string? FieldOf(StubRequest request, string name)
    {
        using var body = JsonDocument.Parse(request.Body);
        return body.RootElement.GetProperty(name).GetString();
    }

    private Task MergeAsync() =>
        _host.MergePullRequestAsync(Item(7), CommitId.Parse(HeadSha), Secrets, TestContext.Current.CancellationToken);

    private Task RemoveAsync(string name) =>
        _host.RemoveOwnerLabelsAsync(Item(5), [OwnerLabel.Parse(name)], Secrets, TestContext.Current.CancellationToken);
}
