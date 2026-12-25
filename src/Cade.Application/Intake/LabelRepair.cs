using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

internal static class LabelRepair
{
    /// <summary>
    /// False for a task in a leased state or in delivering, because such a task is about to change its labels itself.
    /// </summary>
    public static bool Applies(TaskState state) => !state.IsLeased && state != TaskState.Delivering;

    public static OutboxPurpose Purpose(string prefix, DateTimeOffset stateSince) =>
        OutboxPurpose.For(prefix, stateSince.ToUnixTimeSeconds());
}
