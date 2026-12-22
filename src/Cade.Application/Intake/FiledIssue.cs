using Cade.Domain.Findings;
using Cade.Domain.Repositories;

namespace Cade.Application.Intake;

public sealed record FiledIssue(FindingKey Finding, IssueNumber Issue);
