namespace Cade.Domain.Errors;

public sealed class StoredDataException(string table, string key, string reason, Exception? innerException = null)
    : EnvironmentException($"The {table} row {key} cannot be read, {reason}.", innerException)
{
    public string Table { get; } = table;

    public string Key { get; } = key;
}
