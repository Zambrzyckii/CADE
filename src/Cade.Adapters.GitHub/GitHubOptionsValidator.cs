using Microsoft.Extensions.Options;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubOptionsValidator : IValidateOptions<GitHubOptions>
{
    public ValidateOptionsResult Validate(string? name, GitHubOptions options)
    {
        var failures = new List<string>();
        if (!options.CloneUrlTemplate.Contains("{0}", StringComparison.Ordinal))
        {
            failures.Add($"{GitHubOptions.SectionName}:{nameof(GitHubOptions.CloneUrlTemplate)} must contain {{0}}.");
        }

        if (!IsHttpsUrl(options.ApiBaseUrl))
        {
            failures.Add($"{GitHubOptions.SectionName}:{nameof(GitHubOptions.ApiBaseUrl)} must be an absolute https URL.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
