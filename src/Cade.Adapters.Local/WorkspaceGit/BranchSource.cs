using Cade.Domain.Repositories;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed record BranchSource(string GitDirectory, AgentBranch Branch);
