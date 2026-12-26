using Cade.Application.Ports.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

// Each caller deletes after its outcome is settled, so a failed delete must not replace that outcome.
internal static class WorkspaceCleanup
{
    public static string? TryDeleteWorkspace(IWorkspaceStore workspaces, Workspace workspace)
    {
        try
        {
            workspaces.DeleteWorkspace(workspace);
            return null;
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }

    public static string? TryDeleteGitDirectory(IWorkspaceStore workspaces, Workspace workspace)
    {
        try
        {
            workspaces.DeleteGitDirectory(workspace);
            return null;
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }
}
