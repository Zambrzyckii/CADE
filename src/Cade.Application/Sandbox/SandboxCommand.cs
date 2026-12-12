namespace Cade.Application.Sandbox;

public sealed record SandboxCommand(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment);
