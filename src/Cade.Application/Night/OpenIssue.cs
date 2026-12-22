using Cade.Domain.Repositories;

namespace Cade.Application.Night;

public sealed record OpenIssue(IssueNumber Number, string Title);
