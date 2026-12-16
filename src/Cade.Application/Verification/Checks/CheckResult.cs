namespace Cade.Application.Verification.Checks;

// Output is the check's stdout lines joined with '\n', the last 64 KiB when longer.
public sealed record CheckResult(string Name, CheckRung Rung, CheckStatus Status, long? ExitCode, string Output);
