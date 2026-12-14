using System.Globalization;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

internal static class LabelRepair
{
    // Only a settled task is repaired. A task in a leased state or in delivering is about to change its labels itself.
    public static bool Applies(TaskState state) => !state.IsLeased && state != TaskState.Delivering;

    public static string Purpose(string prefix, DateTimeOffset stateSince) =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}-{stateSince.ToUnixTimeSeconds()}");
}
