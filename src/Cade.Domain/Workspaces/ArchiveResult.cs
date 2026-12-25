namespace Cade.Domain.Workspaces;

public abstract record ArchiveResult(WorkspaceLocation Workspace)
{
    public sealed record Archived(WorkspaceLocation Workspace, string Archive) : ArchiveResult(Workspace);

    public sealed record NotArchived(WorkspaceLocation Workspace, string Failure) : ArchiveResult(Workspace);
}
