using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Outbox;

internal sealed record OutboxFailure(
    long Id, string IdempotencyKey, TaskKey? Task, int? Attempt, OutboxActionType Type, string Error);
