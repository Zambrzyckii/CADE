using Microsoft.Extensions.Options;

namespace Cade.Application.Night;

internal sealed class NightOptionsValidator : IValidateOptions<NightOptions>
{
    private const int MinimumPollSeconds = 60;

    public ValidateOptionsResult Validate(string? name, NightOptions options)
    {
        var failures = new List<string>();
        var startIsTime = IsTime(options.WindowStart, nameof(NightOptions.WindowStart), failures);
        var endIsTime = IsTime(options.WindowEnd, nameof(NightOptions.WindowEnd), failures);
        if (startIsTime && endIsTime && options.WindowStart == options.WindowEnd)
        {
            failures.Add(
                $"{NightOptions.SectionName}:{nameof(NightOptions.WindowEnd)} must differ from "
                + $"{nameof(NightOptions.WindowStart)}.");
        }

        if (options.MaxCostUsdPerNight <= 0)
        {
            failures.Add($"{NightOptions.SectionName}:{nameof(NightOptions.MaxCostUsdPerNight)} must be above 0.");
        }

        if (options.MaxRunsPerNight < 1)
        {
            failures.Add($"{NightOptions.SectionName}:{nameof(NightOptions.MaxRunsPerNight)} must be at least 1.");
        }

        if (options.PollSeconds < MinimumPollSeconds)
        {
            failures.Add(
                $"{NightOptions.SectionName}:{nameof(NightOptions.PollSeconds)} must be at least {MinimumPollSeconds}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsTime(string value, string key, List<string> failures)
    {
        if (NightWindow.TryParseTime(value, out _))
        {
            return true;
        }

        failures.Add($"{NightOptions.SectionName}:{key} must be a time written as {NightWindow.TimeFormat}.");
        return false;
    }
}
