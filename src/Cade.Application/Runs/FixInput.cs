using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record FixInput(Workspace Source, CommitId Commit, string Failure, string? Handoff);
