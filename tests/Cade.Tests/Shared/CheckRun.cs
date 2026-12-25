using Cade.Application.Sandbox.Session;

namespace Cade.Tests.Shared;

internal sealed record CheckRun(SandboxExit Exit, List<string> StdOut, List<string> StdErr);
