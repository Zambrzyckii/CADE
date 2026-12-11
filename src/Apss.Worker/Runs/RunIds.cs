using System.Globalization;

namespace Apss.Worker.Runs;

public static class RunIds
{
    public static string Create(string taskId, TimeProvider clock) =>
        taskId + "-" + clock.GetUtcNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
}
