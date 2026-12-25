using Cade.Domain.Agents;

namespace Cade.Domain.Runs.Record;

public sealed record RunRecord(RunIdentity Identity, RunProvenance Provenance, AgentTelemetry? Telemetry, RunResult Result);
