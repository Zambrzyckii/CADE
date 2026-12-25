using Microsoft.Extensions.Options;

namespace Cade.Adapters.Local.Storage;

/// <summary>
/// Only a set path is checked, because <see cref="StorageLayout.Resolve"/> replaces an empty one with a default.
/// </summary>
internal sealed class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        var failures = new List<string>();
        AbsoluteWhenSet(options.DataRoot, nameof(StorageOptions.DataRoot), failures);
        AbsoluteWhenSet(options.SecretsFile, nameof(StorageOptions.SecretsFile), failures);
        AbsoluteWhenSet(options.PostgresEnvFile, nameof(StorageOptions.PostgresEnvFile), failures);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void AbsoluteWhenSet(string path, string key, List<string> failures)
    {
        if (path.Length > 0 && !Path.IsPathFullyQualified(path))
        {
            failures.Add($"{StorageOptions.SectionName}:{key} must be an absolute path.");
        }
    }
}
