using System.Net;
using Cade.Adapters.GitHub;
using Cade.Domain.Errors;
using Octokit;

namespace Cade.Tests.Adapters.GitHub;

public sealed class GitHubCallsTests
{
    private const string Subject = "test/sample#7";

    [Theory]
    [InlineData("rate limit")]
    [InlineData("secondary rate limit")]
    [InlineData("abuse")]
    [InlineData("429")]
    [InlineData("500")]
    [InlineData("503")]
    [InlineData("transport")]
    [InlineData("timeout")]
    public async Task Failures_that_may_pass_later_are_transient(string kind)
    {
        Exception failure = kind switch
        {
            "rate limit" => new RateLimitExceededException(new Answer(HttpStatusCode.Forbidden)),
            "secondary rate limit" => new SecondaryRateLimitExceededException(new Answer(HttpStatusCode.Forbidden)),
            "abuse" => new AbuseException(new Answer(HttpStatusCode.Forbidden)),
            "429" => new ApiException("Too Many Requests", HttpStatusCode.TooManyRequests),
            "500" => new ApiException("Server Error", HttpStatusCode.InternalServerError),
            "503" => new ApiException("Unavailable", HttpStatusCode.ServiceUnavailable),
            "transport" => new HttpRequestException("Connection refused"),
            _ => new TaskCanceledException("The request was canceled.", new TimeoutException()),
        };

        var error = await Assert.ThrowsAsync<TransientException>(() => FailWith(failure));

        Assert.Same(failure, error.InnerException);
        Assert.Contains(Subject, error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Refused_token_is_unavailable(HttpStatusCode status)
    {
        ApiException failure = status == HttpStatusCode.Unauthorized
            ? new AuthorizationException(status, new InvalidOperationException("Bad credentials"))
            : new ForbiddenException(new Answer(status));

        var error = await Assert.ThrowsAsync<UnavailableException>(() => FailWith(failure));

        Assert.Same(failure, error.InnerException);
        Assert.Contains($"{(int)status}", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task Missing_target_of_a_command_is_a_state_change_that_names_it(HttpStatusCode status)
    {
        var failure = new NotFoundException("Not Found", status);

        var error = await Assert.ThrowsAsync<StateChangedException>(() => FailWith(failure));

        Assert.Equal($"GitHub answered {(int)status} for test/sample#7, which does not exist or is gone.", error.Message);
        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public async Task Other_refusal_is_a_state_change_with_the_answer_of_github()
    {
        var failure = new ApiException("Validation Failed", HttpStatusCode.UnprocessableEntity);

        var error = await Assert.ThrowsAsync<StateChangedException>(() => FailWith(failure));

        Assert.Equal("GitHub refused the call for test/sample#7 with 422: Validation Failed", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task Lookup_returns_missing_for_a_404_or_410(HttpStatusCode status)
    {
        var found = await GitHubCalls.Guard(
            () => Task.FromException<string?>(new ApiException("Not Found", status)),
            Subject,
            missing: null,
            CancellationToken.None);

        Assert.Null(found);
    }

    [Fact]
    public async Task Lookup_translates_every_other_failure()
    {
        await Assert.ThrowsAsync<TransientException>(
            () => GitHubCalls.Guard(
                () => Task.FromException<string?>(new ApiException("Server Error", HttpStatusCode.BadGateway)),
                Subject,
                missing: null,
                CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation_of_the_caller_passes_unchanged()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var failure = new TaskCanceledException("The operation was canceled.");

        var error = await Assert.ThrowsAsync<TaskCanceledException>(
            () => GitHubCalls.Guard(() => Task.FromException<int>(failure), Subject, cancellation.Token));

        Assert.Same(failure, error);
    }

    private static Task<int> FailWith(Exception failure) =>
        GitHubCalls.Guard(() => Task.FromException<int>(failure), Subject, CancellationToken.None);

    private sealed class Answer(HttpStatusCode status) : IResponse
    {
        public object Body => "";

        public IReadOnlyDictionary<string, string> Headers { get; } = new Dictionary<string, string>();

        public ApiInfo ApiInfo => new(
            new Dictionary<string, Uri>(), [], [], "", new RateLimit(0, 0, 0), TimeSpan.Zero);

        public HttpStatusCode StatusCode => status;

        public string ContentType => "application/json";
    }
}
