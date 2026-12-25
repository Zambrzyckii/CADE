using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed record AppliedCommand(OwnerCommand Command, string Appendix, IReadOnlyList<PurposedOutboxAction> Actions);
