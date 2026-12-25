using System.Net;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Octokit;

namespace Cade.Adapters.GitHub;

internal static class GitHubCalls
{
    public static async Task<T> Guard<T>(Func<Task<T>> call, string subject, CancellationToken ct)
    {
        try
        {
            return await call();
        }
        catch (ApiException exception)
        {
            throw Failure(exception, subject);
        }
        catch (HttpRequestException exception)
        {
            throw new TransientException($"GitHub could not be reached for {subject}: {exception.Message}", exception);
        }
        catch (TaskCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new TransientException($"The GitHub call for {subject} timed out.", exception);
        }
    }

    public static Task<T> Guard<T>(Func<Task<T>> call, string subject, T missing, CancellationToken ct) =>
        Guard(
            async () =>
            {
                try
                {
                    return await call();
                }
                catch (ApiException exception) when (IsMissing(exception))
                {
                    return missing;
                }
            },
            subject,
            ct);

    public static string Subject(RepositoryId repository, int number) => $"{repository}#{number}";

    private static EnvironmentException Failure(ApiException exception, string subject)
    {
        var status = (int)exception.StatusCode;
        return exception switch
        {
            RateLimitExceededException or SecondaryRateLimitExceededException or AbuseException
                or { StatusCode: HttpStatusCode.TooManyRequests } =>
                new TransientException($"GitHub limited the rate of calls for {subject}.", exception),
            _ when status >= 500 => new TransientException($"GitHub answered {status} for {subject}.", exception),
            { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => new UnavailableException(
                $"GitHub refused the token with {status} for {subject}. Check the token and its permissions.", exception),
            _ when IsMissing(exception) => new StateChangedException(
                $"GitHub answered {status} for {subject}, which does not exist or is gone.", exception),
            _ => new StateChangedException(
                $"GitHub refused the call for {subject} with {status}: {exception.Message}", exception),
        };
    }

    private static bool IsMissing(ApiException exception) =>
        exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;
}
