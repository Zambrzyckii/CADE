using Cade.Domain.Repositories;

namespace Cade.Application.Night.Triage;

public sealed record OpenIssue(IssueNumber Number, string Title);
