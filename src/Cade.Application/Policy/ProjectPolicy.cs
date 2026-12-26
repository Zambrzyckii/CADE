namespace Cade.Application.Policy;

// ExternalReviewers are account ids, not logins, because an account can change its login and another take it.
public sealed record ProjectPolicy(
    IReadOnlyList<NeverAloneRule> NeverAlone, IReadOnlyList<RoutineCategory> Routine, string DefaultCategory,
    IReadOnlyList<long> ExternalReviewers, SelfStartGate SelfStart);
