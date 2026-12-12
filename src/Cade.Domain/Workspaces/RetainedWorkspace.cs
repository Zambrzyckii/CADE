namespace Cade.Domain.Workspaces;

public sealed record RetainedWorkspace(WorkspaceLocation Location, GitMetadataState GitMetadata, string? HideFailure);
