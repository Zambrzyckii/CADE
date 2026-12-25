using Cade.Domain.Repositories;

namespace Cade.Application.Runs.Kinds.Fix;

public sealed record ContinueInput(CommitId LastPushed, string Brief);
