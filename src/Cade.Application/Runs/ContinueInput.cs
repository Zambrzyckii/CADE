using Cade.Domain.Repositories;

namespace Cade.Application.Runs;

public sealed record ContinueInput(CommitId LastPushed, string Brief);
