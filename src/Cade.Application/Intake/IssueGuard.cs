using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

internal static class IssueGuard
{
    // One issue that fails must not keep a job from the issues after it, so the failure is logged with its redacted message
    // and the job goes on. Only a stop of the pass gets through. A cancellation without a stop, such as a request timeout,
    // is a failure of the issue like any other.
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
