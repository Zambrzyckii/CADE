using Cade.Adapters.GitHub;
using Cade.Adapters.GitHub.Items;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub.Items;

public sealed class GitHubCommitChecksTests : IAsyncLifetime
{
    private const string Sha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string RunsPath = $"/repos/test/sample/commits/{Sha}/check-runs";
    private const string StatusPath = $"/repos/test/sample/commits/{Sha}/status";
    private const string Passed = """{"status":"completed","conclusion":"success"}""";
    private const string NoStatus = """{"state":"pending","total_count":0}""";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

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

    [Theory]
    [InlineData($$"""{"total_count":2,"check_runs":[{{Passed}},{"status":"completed","conclusion":"failure"}]}""", NoStatus)]
    [InlineData("""{"total_count":0,"check_runs":[]}""", """{"state":"failure","total_count":1}""")]
    public async Task A_failed_run_or_a_failed_status_reads_as_failed(string runs, string status)
    {
        Assert.Equal(CommitChecksStatus.Failed, await ChecksOfAsync(runs, status));
    }

    [Theory]
    [InlineData("""{"total_count":1,"check_runs":[{"status":"in_progress","conclusion":null}]}""", NoStatus)]
    [InlineData("""{"total_count":0,"check_runs":[]}""", """{"state":"pending","total_count":1}""")]
    public async Task A_run_that_still_works_or_a_pending_status_reads_as_running(string runs, string status)
    {
        Assert.Equal(CommitChecksStatus.Running, await ChecksOfAsync(runs, status));
    }

    [Fact]
    public async Task A_commit_without_a_check_reads_as_none()
    {
        Assert.Equal(CommitChecksStatus.None, await ChecksOfAsync("""{"total_count":0,"check_runs":[]}""", NoStatus));
    }

    [Fact]
    public async Task Neutral_and_skipped_runs_pass()
    {
        var runs = $$"""
            {"total_count":3,"check_runs":[{{Passed}},
             {"status":"completed","conclusion":"neutral"},{"status":"completed","conclusion":"skipped"}]}
            """;

        Assert.Equal(CommitChecksStatus.Passed, await ChecksOfAsync(runs, """{"state":"success","total_count":1}"""));
    }

    [Theory]
    [InlineData("""{"status":"completed","conclusion":"quarantined"}""", CommitChecksStatus.Failed)]
    [InlineData("""{"status":"waiting_for_review","conclusion":null}""", CommitChecksStatus.Running)]
    public async Task An_unknown_word_reads_as_failed_or_running(string run, CommitChecksStatus expected)
    {
        Assert.Equal(expected, await ChecksOfAsync($$"""{"total_count":1,"check_runs":[{{run}}]}""", NoStatus));
    }

    [Fact]
    public async Task Runs_that_did_not_all_come_back_are_unavailable()
    {
        var read = () => ChecksOfAsync($$"""{"total_count":3,"check_runs":[{{Passed}}]}""", NoStatus);

        var refusal = await Assert.ThrowsAsync<UnavailableException>(read);

        Assert.Equal("GitHub gave 1 of 3 check runs for test/sample.", refusal.Message);
    }

    [Fact]
    public async Task A_refused_read_is_unavailable()
    {
        _server.Answer("GET", RunsPath, 403, """{"message":"Resource not accessible by personal access token"}""");
        _server.Answer("GET", StatusPath, 200, NoStatus);

        var refusal = await Assert.ThrowsAsync<UnavailableException>(ReadAsync);

        Assert.Contains("403", refusal.Message);
    }

    private Task<CommitChecksStatus> ChecksOfAsync(string runs, string status)
    {
        _server.Answer("GET", RunsPath, 200, runs);
        _server.Answer("GET", StatusPath, 200, status);

        return ReadAsync();
    }

    private Task<CommitChecksStatus> ReadAsync() =>
        _host.ChecksOfAsync(Repository, CommitId.Parse(Sha), Secrets, TestContext.Current.CancellationToken);
}
