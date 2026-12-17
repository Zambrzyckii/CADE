using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs;

public sealed class ProvenanceFactory(
    IAgentCli cli, ISandboxRuntime runtime, IOptionsMonitor<AgentProfileOptions> profiles)
{
    public RunProvenance For(PreparedRun prepared, AgentTelemetry? telemetry, RunKind kind) => new(
        prepared.HarnessVersion,
        prepared.Image.Id,
        runtime.Name,
        new AgentVersion(
            cli.Name,
            telemetry?.Session?.CliVersion ?? prepared.Image.Reference.Tag ?? prepared.Image.Reference.Value),
        telemetry?.Session?.Model ?? profiles.Get(
            kind == RunKind.Review ? AgentProfileOptions.ReviewSectionName : AgentProfileOptions.AgentSectionName).Model);
}
