using Cade.Application.Ports;
using Cade.Application.Secrets;
using Cade.Domain.Errors;
using Cade.Domain.Secrets;

namespace Cade.Adapters.Local.Secrets;

internal sealed class SecretsFileStore(string path, IEnumerable<RequiredSecret> required) : ISecretStore
{
    private const UnixFileMode GroupOrOther =
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    public SecretSet Load()
    {
        if (!File.Exists(path))
        {
            throw new InvalidInputException($"Secrets file '{path}' does not exist.");
        }

        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The secrets file mode can only be checked on Unix.");
        }

        if ((File.GetUnixFileMode(path) & GroupOrOther) != 0)
        {
            throw new InvalidInputException(
                $"Secrets file '{path}' is accessible by group or others. Run chmod 600 '{path}'.");
        }

        var pairs = SecretsFileParser.Parse(File.ReadLines(path));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var repeated = pairs.Select(pair => pair.Key).FirstOrDefault(key => !seen.Add(key));
        if (repeated is not null)
        {
            throw new InvalidInputException($"Secrets file '{path}' sets {repeated} more than once.");
        }

        var values = pairs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return new SecretSet(required.Select(item => new Secret(item.Key, Require(values, item.Key))));
    }

    private string Require(IReadOnlyDictionary<string, string> values, SecretKey key) =>
        values.TryGetValue(key.Name, out var value) && value.Length > 0
            ? value
            : throw new InvalidInputException($"Secrets file '{path}' has no value for {key.Name}.");
}
