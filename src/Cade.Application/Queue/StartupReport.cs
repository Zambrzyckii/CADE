namespace Cade.Application.Queue;

public sealed record StartupReport(int SandboxesRemoved, int WorkspacesArchived, int GitDirectoriesRemoved, int NetworksRemoved);
