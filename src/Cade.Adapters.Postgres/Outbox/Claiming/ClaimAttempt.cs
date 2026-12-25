namespace Cade.Adapters.Postgres.Outbox.Claiming;

internal abstract record ClaimAttempt
{
    public sealed record Claimed(PostgresOutboxClaim Claim) : ClaimAttempt;

    public sealed record NothingLeft : ClaimAttempt;

    public sealed record TryAgain : ClaimAttempt;
}
