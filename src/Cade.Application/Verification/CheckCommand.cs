namespace Cade.Application.Verification;

public sealed record CheckCommand(string Name, string Run, int TimeoutSeconds);
