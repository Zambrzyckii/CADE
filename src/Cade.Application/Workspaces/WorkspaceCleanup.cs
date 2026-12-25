using Cade.Application.Ports;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

/// <summary>
/// Each caller deletes after its outcome is settled, so a failed delete must not replace that outcome.
/// The caller reports the message its own way, and StartupSweep clears what is left on the next start.
/// </summary>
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
