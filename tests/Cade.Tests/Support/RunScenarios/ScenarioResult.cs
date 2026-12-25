using Cade.Adapters.Local.Runs;
using Cade.Application.Runs;
using Cade.Domain.Runs;

namespace Cade.Tests.Support.RunScenarios;

internal sealed record ScenarioResult(
    RunOutcome Outcome, RunRecordDocument Record, WorkspaceState Workspace, bool RemoteHasAgentBranch, RunReport Report);
