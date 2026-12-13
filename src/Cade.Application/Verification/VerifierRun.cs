using Cade.Domain.Runs;

namespace Cade.Application.Verification;

public sealed record VerifierRun(RunId Run, IReadOnlyList<CheckResult> Checks);
