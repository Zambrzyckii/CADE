using Cade.Domain.Findings;
using Cade.Domain.Repositories;

namespace Cade.Application.Intake.FiledIssues;

public sealed record FiledIssue(FindingKey Finding, IssueNumber Issue);
