using Cade.Application.Agents;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Preparation;
using Cade.Domain.Agents;
using Cade.Domain.Runs.Record;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs;

public sealed class ProvenanceFactory(
    IAgentCli cli, ISandboxRuntime runtime, IOptionsMonitor<AgentProfileOptions> profiles, IEnumerable<RunKindDefinition> kinds)
{
    public RunProvenance For(PreparedRun prepared, AgentTelemetry? telemetry, RunRequest request) => new(
        prepared.HarnessVersion,
        prepared.Image.Id,
        runtime.Name,
        new AgentVersion(
            cli.Name,
            telemetry?.Session?.CliVersion ?? prepared.Image.Reference.Tag ?? prepared.Image.Reference.Value),
        telemetry?.Session?.Model ?? profiles.Get(RunKindDefinition.For(kinds, request).OptionsName).Model);
}
