using Cade.Domain.Agents;
using Cade.Domain.Harness;

namespace Cade.Domain.Runs;

public sealed record RunProvenance(HarnessVersion Harness, string ImageId, string Runtime, AgentVersion Agent, string Model);
