using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

// Start the new workspace at Commit, held by the orchestrator git directory of Source, instead of at the base.
public sealed record WorkspaceStart(Workspace Source, CommitId Commit);
