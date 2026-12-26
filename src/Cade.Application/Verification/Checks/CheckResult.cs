namespace Cade.Application.Verification.Checks;

// Output is the stdout lines of the check joined with '\n', the last 64 KiB when longer.
public sealed record CheckResult(string Name, CheckRung Rung, CheckStatus Status, long? ExitCode, string Output);
