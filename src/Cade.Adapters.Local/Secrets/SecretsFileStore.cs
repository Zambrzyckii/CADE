using System.Diagnostics.CodeAnalysis;
using Cade.Adapters.Local.Storage;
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

    public SecretSet Read()
    {
        if (!File.Exists(path))
        {
            throw new InvalidInputException($"Secrets file '{path}' does not exist.");
        }

        if (!StorageLayout.HasUnixFileModes)
        {
            throw new PlatformNotSupportedException("The secrets file mode can only be checked on Unix.");
        }

        if ((File.GetUnixFileMode(path) & GroupOrOther) != 0)
        {
            throw new InvalidInputException(
                $"Secrets file '{path}' is accessible by group or others. Run chmod 600 '{path}'.");
        }

        var entries = ReadEntries();
        RejectRepeatedKey(entries);

        var values = entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        return new SecretSet(required.Select(item => new Secret(item.Key, Require(values, item.Key))));
    }

    public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
    {
        try
        {
            loaded = Read();
            failure = null;
            return true;
        }
        catch (Exception exception) when (exception is InvalidInputException or IOException or UnauthorizedAccessException)
        {
            loaded = null;
            failure = exception.Message;
            return false;
        }
    }

    private IReadOnlyList<SecretsFileEntry> ReadEntries()
    {
        try
        {
            return SecretsFileParser.Parse(File.ReadLines(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidInputException(
                $"Secrets file '{path}' cannot be read: {exception.Message.TrimEnd('.')}.", exception);
        }
    }

    /// <summary>
    /// The message names the key only when it is a registered key.
    /// The file may hold a line that is no key name, and the message must never print it.
    /// scripts/lib/secrets.sh applies the same rule.
    /// </summary>
    private void RejectRepeatedKey(IReadOnlyList<SecretsFileEntry> entries)
    {
        var firstLines = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (firstLines.TryAdd(entry.Key, entry.Line))
            {
                continue;
            }

            throw new InvalidInputException(
                required.Any(item => item.Key.Value == entry.Key)
                    ? $"Secrets file '{path}' sets {entry.Key} more than once."
                    : $"Secrets file '{path}' sets the same key on lines {firstLines[entry.Key]} and {entry.Line}.");
        }
    }

    private string Require(Dictionary<string, string> values, SecretKey key) =>
        values.TryGetValue(key.Value, out var value) && value.Length > 0
            ? value
            : throw new InvalidInputException($"Secrets file '{path}' has no value for {key.Value}.");
}
