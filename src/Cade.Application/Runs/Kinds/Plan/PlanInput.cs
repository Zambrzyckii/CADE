namespace Cade.Application.Runs.Kinds.Plan;

/// <summary>Feedback holds the problems of the split that the previous attempt refused, or null.</summary>
public sealed record PlanInput(string? Feedback);
