namespace Cade.Application.Verification.Checks;

public sealed record CheckCommand(string Name, string Run, int TimeoutSeconds);
