using Cade.Domain.Repositories;

namespace Cade.Application.Runs.Kinds.Review;

public sealed record ReviewInput(CommitId Commit, string Diff, string? Handoff);
