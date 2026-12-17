namespace Cade.Domain.Workspaces;

public abstract record ArchiveResult(WorkspaceLocation Workspace)
{
    // Archive is the .tar path.
    public sealed record Archived(WorkspaceLocation Workspace, string Archive) : ArchiveResult(Workspace);

    // The folder stays where it was.
    public sealed record NotArchived(WorkspaceLocation Workspace, string Failure) : ArchiveResult(Workspace);
}
