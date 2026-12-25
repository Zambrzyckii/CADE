using Cade.Domain.Agents;
using Cade.Domain.Harness;

namespace Cade.Domain.Runs.Record;

public sealed record RunProvenance(
    HarnessVersion HarnessVersion, string ImageId, string Runtime, AgentVersion AgentVersion, string Model);
