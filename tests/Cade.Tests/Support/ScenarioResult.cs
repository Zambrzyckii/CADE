using Cade.Adapters.Local.Runs;
using Cade.Domain.Runs;

namespace Cade.Tests.Support;

internal sealed record ScenarioResult(
    RunOutcome Outcome, Uri? PullRequest, RunRecordDocument Record, WorkspaceState Workspace, bool RemoteHasAgentBranch);
