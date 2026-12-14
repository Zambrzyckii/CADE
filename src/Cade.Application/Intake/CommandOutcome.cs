using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public sealed record CommandOutcome(CommandStatus Status, TaskState State);
