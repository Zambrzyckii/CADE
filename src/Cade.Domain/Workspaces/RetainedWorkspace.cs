namespace Cade.Domain.Workspaces;

// Exactly one of Archive and Failure is set. Archive is the .tar path. With Failure the folder stays where it was.
public sealed record RetainedWorkspace(WorkspaceLocation Workspace, string? Archive, string? Failure);
