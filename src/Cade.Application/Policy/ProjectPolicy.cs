namespace Cade.Application.Policy;

public sealed record ProjectPolicy(
    IReadOnlyList<NeverAloneRule> NeverAlone, IReadOnlyList<RoutineCategory> Routine, string DefaultCategory);
