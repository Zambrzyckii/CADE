using System.Net;
using Cade.Adapters.Docker;
using Cade.Domain.Errors;
using Docker.DotNet;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerCallsTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Failure_of_the_daemon_is_transient(HttpStatusCode status)
    {
        var failure = new DockerApiException(status, """{"message":"daemon failure"}""");

        var error = await Assert.ThrowsAsync<TransientException>(() => FailWith(failure));

        Assert.Equal($$"""Docker answered {{(int)status}}: {"message":"daemon failure"}""", error.Message);
        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public async Task Refusal_is_unavailable()
    {
        var failure = new DockerApiException(HttpStatusCode.Conflict, """{"message":"name in use"}""");

        var error = await Assert.ThrowsAsync<UnavailableException>(() => FailWith(failure));

        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public async Task Missing_image_is_unavailable()
    {
        var failure = new DockerImageNotFoundException(HttpStatusCode.NotFound, """{"message":"No such image"}""");

        await Assert.ThrowsAsync<UnavailableException>(() => FailWith(failure));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, typeof(UnavailableException))]
    [InlineData(HttpStatusCode.InternalServerError, typeof(TransientException))]
    public async Task Given_message_replaces_the_answer_of_the_daemon(HttpStatusCode status, Type category)
    {
        var error = await Assert.ThrowsAnyAsync<EnvironmentException>(
            () => DockerCalls.Guard(() => Task.FromException(new DockerApiException(status, "")), "Start the proxy."));

        Assert.IsType(category, error);
        Assert.Equal("Start the proxy.", error.Message);
    }

    [Fact]
    public async Task Transport_failure_passes_unchanged()
    {
        var failure = new HttpRequestException("Connection refused");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => FailWith(failure));

        Assert.Same(failure, error);
    }

    private static Task<int> FailWith(Exception failure) => DockerCalls.Guard(() => Task.FromException<int>(failure));
}
