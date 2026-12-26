using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.OpenTelemetry;

internal sealed class TelemetryOptionsValidator : IValidateOptions<TelemetryOptions>
{
    public ValidateOptionsResult Validate(string? name, TelemetryOptions options)
    {
        if (!string.IsNullOrEmpty(options.OtlpEndpoint) && !TryParseEndpoint(options.OtlpEndpoint, out _))
        {
            return ValidateOptionsResult.Fail(
                $"{TelemetryOptions.SectionName}:{nameof(TelemetryOptions.OtlpEndpoint)} "
                + "must be empty or an absolute http or https URL.");
        }

        return ValidateOptionsResult.Success;
    }

    public static bool TryParseEndpoint(string? value, [NotNullWhen(true)] out Uri? endpoint)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out endpoint))
        {
            return false;
        }

        return endpoint.Scheme == Uri.UriSchemeHttp || endpoint.Scheme == Uri.UriSchemeHttps;
    }
}
