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

    private const string AnthropicKeyCharacters = "A-Za-z0-9_-";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex Tokens = new(
        string.Join(
            "|",
            Token(
                prefix: Regex.Escape(AnthropicKeyPrefix),
                characters: AnthropicKeyCharacters,
                minimum: AnthropicKeyMinimumLength),
            Token(
                prefix: $"(?:{GitHubClassicPrefixes})",
                characters: "A-Za-z0-9",
                minimum: GitHubClassicMinimumLength),
            Token(
                prefix: Regex.Escape(GitHubFineGrainedPrefix),
                characters: "A-Za-z0-9_",
                minimum: GitHubFineGrainedMinimumLength)),
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        MatchTimeout);

    private static readonly Regex AnthropicKeys = new(
        Token(prefix: Regex.Escape(AnthropicKeyPrefix), characters: AnthropicKeyCharacters, minimum: 0),
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        MatchTimeout);

    public static string Redact(string text) => Tokens.Replace(text, SecretSet.RedactionMarker);

    // The secret scan refuses a text for the prefix alone, and Redact keeps a prefix that too few characters follow. The
    // result here never holds the prefix.
    public static string RedactAnthropicKeys(string text) => AnthropicKeys.Replace(text, SecretSet.RedactionMarker);

    private static string Token(string prefix, string characters, int minimum) =>
        $"{prefix}[{characters}]{{{minimum},}}";
}
