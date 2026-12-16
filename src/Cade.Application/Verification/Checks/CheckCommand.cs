namespace Cade.Application.Verification.Checks;

public sealed record CheckCommand(string Name, string CommandLine, int TimeoutSeconds);
