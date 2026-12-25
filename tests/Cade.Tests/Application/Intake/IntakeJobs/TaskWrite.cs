using Cade.Application.Outbox;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed record TaskWrite(TaskKey Task, int Attempt, TaskState Expected, IReadOnlyList<PurposedOutboxAction> Actions);
