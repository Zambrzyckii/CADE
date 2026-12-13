using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record FixInput(Workspace Head, CommitId Commit, string Failure, string? Handoff);
