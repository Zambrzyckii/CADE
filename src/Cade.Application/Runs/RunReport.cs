using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record RunReport(RunOutcome Outcome, Uri? PullRequest, string RecordLocation, RetainedWorkspace? RetainedWorkspace);
