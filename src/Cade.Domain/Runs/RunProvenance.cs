using Cade.Domain.Agents;
using Cade.Domain.Harness;

namespace Cade.Domain.Runs;

public sealed record RunProvenance(
    HarnessVersion HarnessVersion, string ImageId, string Runtime, AgentVersion AgentVersion, string Model);
