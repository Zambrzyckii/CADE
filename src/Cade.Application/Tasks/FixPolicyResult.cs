namespace Cade.Application.Tasks;

public sealed record FixPolicyResult(TaskStepResult Result, string? Brief, bool SizeRound);
