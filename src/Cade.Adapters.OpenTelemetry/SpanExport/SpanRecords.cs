using System.Diagnostics;
using System.Globalization;
using Cade.Application.Telemetry;

namespace Cade.Adapters.OpenTelemetry.SpanExport;

internal static class SpanRecords
{
    public static SpanRecord Of(Activity span)
    {
        var texts = new Dictionary<string, string>();
        var numbers = new Dictionary<string, double>();
        foreach (var (key, value) in span.EnumerateTagObjects())
        {
            if (IsNumber(value))
            {
                numbers[key] = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            else
            {
                texts[key] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
        }

        return new SpanRecord(
            TraceId: span.TraceId.ToHexString(),
            SpanId: span.SpanId.ToHexString(),
            ParentSpanId: span.ParentSpanId == default ? null : span.ParentSpanId.ToHexString(),
            Name: span.DisplayName,
            StartedAt: new DateTimeOffset(span.StartTimeUtc),
            Duration: span.Duration,
            Failed: span.Status == ActivityStatusCode.Error,
            Texts: texts,
            Numbers: numbers,
            Marks: [.. span.Events.Select(mark => new SpanMark(mark.Name, mark.Timestamp))]);
    }

    private static bool IsNumber(object? value) =>
        value is not Enum && Convert.GetTypeCode(value) is >= TypeCode.SByte and <= TypeCode.Decimal;
}
