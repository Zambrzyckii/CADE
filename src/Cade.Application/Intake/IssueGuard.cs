using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

internal static class IssueGuard
{
    /// <summary>
    /// A failure of step is logged with its redacted message and not thrown, so the job goes on with the next issue.
    /// Only a cancellation of ct is thrown, and one without it, such as a request timeout, is a failure like any other.
    /// </summary>
    public static async Task RunAsync(
        ILogger logger, RepositoryId repository, int issue, SecretSet loaded, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.IntakeIssueFailed(logger, issue, repository, loaded.Redact(exception.Message));
        }
    }
}
