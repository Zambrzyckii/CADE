namespace Cade.Domain.Workspaces;

public abstract record ArchiveResult(WorkspaceLocation Workspace)
{
    /// <summary>Archive is the path of the .tar file.</summary>
    public sealed record Archived(WorkspaceLocation Workspace, string Archive) : ArchiveResult(Workspace);

    /// <summary>The folder of the workspace stays where it was.</summary>
    public sealed record NotArchived(WorkspaceLocation Workspace, string Failure) : ArchiveResult(Workspace);
}
