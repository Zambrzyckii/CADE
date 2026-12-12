using Cade.Domain.Agents;

namespace Cade.Application.Sandbox;

public sealed record SandboxExit(long? ExitCode, Termination Termination);
