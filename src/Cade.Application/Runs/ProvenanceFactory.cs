using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Preparation;
using Cade.Domain.Agents;
using Cade.Domain.Runs.Record;

namespace Cade.Application.Runs;

public sealed class ProvenanceFactory(IAgentCli cli, ISandboxRuntime runtime)
{
    public RunProvenance For(PreparedRun prepared, AgentTelemetry? telemetry, string profileModel) => new(
        prepared.HarnessVersion,
        prepared.Image.Id,
        runtime.Name,
        new AgentVersion(
            cli.Name,
            telemetry?.Session?.CliVersion ?? prepared.Image.Reference.Tag ?? prepared.Image.Reference.Value),
        telemetry?.Session?.Model ?? profileModel);
}
