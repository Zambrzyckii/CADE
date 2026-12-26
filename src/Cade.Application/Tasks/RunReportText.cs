using System.Globalization;
using Cade.Domain.Runs.Record;

namespace Cade.Application.Tasks;

internal static class RunReportText
{
    public static string FirstError(RunRecord record) =>
        record.Result.Errors.Count > 0 ? record.Result.Errors[0] : "no error was recorded";

    public static string AgentFailure(RunRecord record)
    {
        if (record.Telemetry?.Finished is { Subtype.Length: > 0 } finished)
        {
            return finished.Subtype;
        }

        return record.Telemetry?.ExitCode is { } code
            ? string.Create(CultureInfo.InvariantCulture, $"exit {code}")
            : "no result";
    }
}
