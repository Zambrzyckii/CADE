using System.Globalization;
using Microsoft.Extensions.Options;

namespace Cade.Application.Telemetry;

public sealed class SpanStoreOptionsValidator : IValidateOptions<SpanStoreOptions>
{
    public const int MostDays = 3650;

    public ValidateOptionsResult Validate(string? name, SpanStoreOptions options)
    {
        if (!IsInRange(options.RetentionDays))
        {
            return ValidateOptionsResult.Fail(
                $"{SpanStoreOptions.SectionName}:{nameof(SpanStoreOptions.RetentionDays)} must be from 0 to {MostDays}.");
        }

        return ValidateOptionsResult.Success;
    }

    // False for a text that is no whole number from 0 to MostDays. An empty or absent text is 0.
    public static bool TryParseDays(string? value, out int days)
    {
        days = 0;
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (!IsInRange(parsed))
        {
            return false;
        }

        days = parsed;
        return true;
    }

    private static bool IsInRange(int days) => days is >= 0 and <= MostDays;
}
