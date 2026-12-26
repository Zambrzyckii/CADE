using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

internal static class IssueGuard
{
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
