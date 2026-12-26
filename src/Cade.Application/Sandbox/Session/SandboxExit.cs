using Cade.Domain.Agents;

namespace Cade.Application.Sandbox.Session;

public sealed record SandboxExit(long? ExitCode, Termination Termination);
