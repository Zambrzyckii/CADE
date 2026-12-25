using Cade.Domain.Errors;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

/// <summary>
/// The one place where a LibGit2Sharp failure becomes a CADE exception.
/// A UserCancelledException under a cancelled token is the abort that a progress handler asked for.
/// It becomes the OperationCanceledException of that token.
/// </summary>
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

    public static void Run(Action call, CancellationToken ct) =>
        Run(
            () =>
            {
                call();
                return true;
            },
            ct);
}
