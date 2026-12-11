using System.Globalization;

namespace Cade.Worker.Runs;

public static class RunIds
{
    public static string Create(string taskId, TimeProvider clock) =>
        taskId + "-" + clock.GetUtcNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
}
