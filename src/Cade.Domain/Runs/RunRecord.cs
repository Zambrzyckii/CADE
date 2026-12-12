using Cade.Domain.Agents;

namespace Cade.Domain.Runs;

public sealed record RunRecord(RunIdentity Identity, RunProvenance Provenance, AgentTelemetry? Agent, RunResult Result);
