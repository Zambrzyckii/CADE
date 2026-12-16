using Cade.Domain.Runs;

namespace Cade.Application.Verification.Checks;

public sealed record VerifierRun(RunId Run, IReadOnlyList<CheckResult> Checks);
