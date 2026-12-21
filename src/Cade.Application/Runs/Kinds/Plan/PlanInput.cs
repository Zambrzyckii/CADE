namespace Cade.Application.Runs.Kinds.Plan;

// Feedback holds the problems of the split that the previous attempt refused, or null.
public sealed record PlanInput(string? Feedback);
