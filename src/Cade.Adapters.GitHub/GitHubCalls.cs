using System.Net;
using Cade.Domain.Errors;
using Octokit;

namespace Cade.Adapters.GitHub;

/// <summary>
/// The one place where an Octokit failure becomes a CADE exception, so that no Octokit type crosses IRepositoryHost.
/// A rate limit, a 5xx answer and a transport failure become a <see cref="TransientException"/>.
/// So does a timeout that is not the cancellation of the caller.
/// A 401 or 403 becomes an <see cref="UnavailableException"/>, because the token needs an operator.
/// A 404, a 410 and every other refusal become a <see cref="StateChangedException"/>.
/// The overload that takes missing returns it for a 404 or 410.
/// The subject names the repository and the number that the call is about.
/// </summary>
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
