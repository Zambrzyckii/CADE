using Cade.Domain.Repositories;

namespace Cade.Application.Workspaces;

// Start the new workspace at the agent branch as the mirror holds it, which must contain LastPushed.
public sealed record PullRequestStart(CommitId LastPushed);
