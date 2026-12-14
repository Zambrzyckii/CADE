using System.Text.RegularExpressions;

namespace Cade.Domain.Secrets;

public static class SecretPatterns
{
    public const string AnthropicKeyPrefix = "sk-ant-";
    public const int AnthropicKeyMinimumLength = 20;
    public const string GitHubClassicPrefixes = "ghp_|gho_|ghu_|ghs_|ghr_";
    public const int GitHubClassicMinimumLength = 30;
    public const string GitHubFineGrainedPrefix = "github_pat_";
    public const int GitHubFineGrainedMinimumLength = 22;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex Tokens = new(
        $"{Regex.Escape(AnthropicKeyPrefix)}[A-Za-z0-9_-]{{{AnthropicKeyMinimumLength},}}"
        + $"|(?:{GitHubClassicPrefixes})[A-Za-z0-9]{{{GitHubClassicMinimumLength},}}"
        + $"|{Regex.Escape(GitHubFineGrainedPrefix)}[A-Za-z0-9_]{{{GitHubFineGrainedMinimumLength},}}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        MatchTimeout);

    public static string Redact(string text) => Tokens.Replace(text, SecretSet.RedactionMarker);
}
