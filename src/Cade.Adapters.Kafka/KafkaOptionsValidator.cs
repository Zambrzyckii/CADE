using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Kafka;

internal sealed class KafkaOptionsValidator : IValidateOptions<KafkaOptions>
{
    public ValidateOptionsResult Validate(string? name, KafkaOptions options)
    {
        if (!string.IsNullOrEmpty(options.BootstrapServers) && !IsServerList(options.BootstrapServers))
        {
            return ValidateOptionsResult.Fail(
                $"{KafkaOptions.SectionName}:{nameof(KafkaOptions.BootstrapServers)} "
                + "must be empty or a list of host:port entries with commas.");
        }

        return ValidateOptionsResult.Success;
    }

    public static bool IsServerList([NotNullWhen(true)] string? value) =>
        !string.IsNullOrEmpty(value) && value.Split(',').All(IsServer);

    /// <summary>An entry is host:port with no scheme and a port from 1 to 65535. An IPv6 host stands in brackets.</summary>
    private static bool IsServer(string entry)
    {
        var colon = entry.LastIndexOf(':');
        if (colon < 1 || entry.Contains('/') || entry.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var host = entry[..colon];
        var isHost = host.AsSpan().ContainsAny('[', ']')
            ? host.StartsWith('[') && host.EndsWith(']') && host.Contains(':')
            : !host.Contains(':');
        return isHost
            && int.TryParse(entry.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port is >= 1 and <= 65535;
    }
}
