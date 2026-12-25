using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake.Commands;

public sealed record OwnerCommand(
    TaskKey TaskKey, int Attempt, CommentId CommentId, OwnerCommandKind Kind, string Text, DateTimeOffset CommentedAt);
