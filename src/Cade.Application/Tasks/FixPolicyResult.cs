namespace Cade.Application.Tasks;

public sealed record FixPolicyResult(StageResult Result, string? Brief, bool UsesSizeRound);
