using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs.Kinds.Fix;

public sealed record FixInput(Workspace Source, CommitId Commit, string Failure, string? Handoff);
