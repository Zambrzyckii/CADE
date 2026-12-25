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

    private static readonly string SplitAnthropicKey =
        $"{Regex.Escape(AnthropicKeyPrefix)}(?![{AnthropicKeyCharacters}]{{{AnthropicKeyMinimumLength}}})";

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

    /// <summary>
    /// Matches a whole key, or a prefix that too few characters follow, with the rest of its line and the whole next line.
    /// A next line that holds such a prefix too takes one line more.
    /// </summary>
    private static readonly Regex AnthropicKeys = new(
        Token(
            prefix: Regex.Escape(AnthropicKeyPrefix),
            characters: AnthropicKeyCharacters,
            minimum: AnthropicKeyMinimumLength)
        + $"|{SplitAnthropicKey}[^\n]*(?:\n(?=[^\n]*{SplitAnthropicKey})[^\n]*)*(?:\n[^\n]*)?",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        MatchTimeout);

    private static readonly Regex AnthropicKeysInTitle = new(
        $"{Regex.Escape(AnthropicKeyPrefix)}[^ ]*",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        MatchTimeout);

    public static string Redact(string text) => Tokens.Replace(text, SecretSet.RedactionMarker);

    /// <summary>
    /// For a text that gets published.
    /// A line break, a quote or an ellipsis can split a key, and <see cref="Redact"/> keeps the prefix of such a key.
    /// The secret scan finds that prefix, and the result here never holds it.
    /// </summary>
    public static string RedactAnthropicKeys(string text) => AnthropicKeys.Replace(text, SecretSet.RedactionMarker);

    /// <summary>
    /// Masks from the prefix to the next space, so the number of words, the start and the end of a title stay valid.
    /// </summary>
    public static string RedactAnthropicKeysInTitle(string title) =>
        AnthropicKeysInTitle.Replace(title, SecretSet.RedactionMarker);

    private static string Token(string prefix, string characters, int minimum) =>
        $"{prefix}[{characters}]{{{minimum},}}";
}
