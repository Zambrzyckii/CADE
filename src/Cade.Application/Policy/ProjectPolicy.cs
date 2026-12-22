namespace Cade.Application.Policy;

// ExternalReviewers holds account ids and not logins, because an account can change its login and another can take it.
public sealed record ProjectPolicy(
    IReadOnlyList<NeverAloneRule> NeverAlone, IReadOnlyList<RoutineCategory> Routine, string DefaultCategory,
    IReadOnlyList<long> ExternalReviewers, SelfStartGate SelfStart);
