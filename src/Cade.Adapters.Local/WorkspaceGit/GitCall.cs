using Cade.Domain.Errors;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class GitCall
{
    public static T Run<T>(Func<T> call, CancellationToken ct)
    {
        try
        {
            return call();
        }
        catch (UserCancelledException) when (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw;
        }
        catch (NotFoundException exception)
        {
            throw new StateChangedException($"Git cannot find a branch, commit or object: {exception.Message}", exception);
        }
    }

    public static T Run<T>(Func<T> call) => Run(call, CancellationToken.None);

    public static void Run(Action call, CancellationToken ct)
    {
        var returning = () =>
        {
            call();
            return true;
        };

        Run(returning, ct);
    }
}
