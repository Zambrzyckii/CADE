namespace Cade.Application.Queue.Recovery;

public sealed record StartupReport(int SandboxesRemoved, int WorkspacesArchived, int GitDirectoriesRemoved, int NetworksRemoved);
