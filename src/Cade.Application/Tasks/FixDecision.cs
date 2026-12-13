namespace Cade.Application.Tasks;

public sealed record FixDecision(TaskStepResult Result, string? Brief, bool SizeRound);
