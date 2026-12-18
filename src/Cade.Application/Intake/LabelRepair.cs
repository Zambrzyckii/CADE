using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

internal static class LabelRepair
{
    // Only a settled task is repaired. A task in a leased state or in delivering is about to change its labels itself.
    public static bool Applies(TaskState state) => !state.IsLeased && state != TaskState.Delivering;

    public static OutboxPurpose Purpose(string prefix, DateTimeOffset stateSince) =>
        OutboxPurpose.For(prefix, stateSince.ToUnixTimeSeconds());
}
