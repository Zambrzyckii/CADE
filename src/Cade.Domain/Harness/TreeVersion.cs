using Cade.Domain.Repositories;

namespace Cade.Domain.Harness;

public sealed record TreeVersion(CommitId Sha, WorkingTreeState State);
