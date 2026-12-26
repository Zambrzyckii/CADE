using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Kafka;

internal sealed class KafkaOptionsValidator : IValidateOptions<KafkaOptions>
{
    private const int LowestPort = 1;
    private const int HighestPort = 65535;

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

    /// <summary>
    /// An entry passes when it is a host, a colon and a port in digits, with no slash and no white space.
    /// The host has no colon of its own, or it stands in square brackets and holds a colon.
    /// </summary>
    private static bool IsServer(string entry)
    {
        var colon = entry.LastIndexOf(':');
        if (colon < 1 || entry.Contains('/') || entry.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var host = entry[..colon];
        var port = entry.AsSpan(colon + 1);

        return IsHost(host) && IsPort(port);
    }

    private static bool IsHost(string host) =>
        host.AsSpan().ContainsAny('[', ']')
            ? host.StartsWith('[') && host.EndsWith(']') && host.Contains(':')
            : !host.Contains(':');

    private static bool IsPort(ReadOnlySpan<char> text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            return false;
        }

        return port is >= LowestPort and <= HighestPort;
    }
}
