using Cade.Domain.Errors;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

// The one place where a LibGit2Sharp failure becomes a CADE exception. Every member of LibGit2WorkspaceGit and the work
// of GitWorkspaceStore.CreateAsync and CheckOutAsync runs inside Run. A UserCancelledException while ct is cancelled is the
// abort that a progress handler asked for, so it becomes the OperationCanceledException of ct. A NotFoundException means
// that a branch, a commit or an object that git was asked for is missing, so it becomes a StateChangedException.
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
