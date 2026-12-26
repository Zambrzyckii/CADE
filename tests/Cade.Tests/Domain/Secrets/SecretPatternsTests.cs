using Cade.Domain.Secrets;

namespace Cade.Tests.Domain.Secrets;

public sealed class SecretPatternsTests
{
    private static readonly string Twenty = new('a', 20);
    private static readonly string Thirty = new('B', 30);
    private static readonly string TwentyTwo = new('c', 22);

    public static TheoryData<string, string> Texts => new()
    {
        { "key sk-ant-" + Twenty + " end", "key *** end" },
        { "sk-ant-api03-" + Twenty + "_-x", "***" },
        { "token ghp_" + Thirty + ".", "token ***." },
        { "gho_" + Thirty, "***" },
        { "ghu_" + Thirty, "***" },
        { "ghs_" + Thirty, "***" },
        { "ghr_" + Thirty, "***" },
        { "pat github_pat_" + TwentyTwo + "_9 ok", "pat *** ok" },
        { "sk-ant- is the prefix", "sk-ant- is the prefix" },
        { "sk-ant-" + new string('a', 19), "sk-ant-" + new string('a', 19) },
        { "ghp_short", "ghp_short" },
        { "ghp_" + new string('a', 29), "ghp_" + new string('a', 29) },
        { "github_pat_" + new string('c', 21), "github_pat_" + new string('c', 21) },
        { "ordinary words and test-github-token", "ordinary words and test-github-token" },
        { "first ghp_" + Thirty + " second sk-ant-" + Twenty + " last", "first *** second *** last" },
        { string.Empty, string.Empty }
    };

    [Theory]
    [MemberData(nameof(Texts))]
    public void Redact_replaces_token_patterns_only(string text, string expected)
    {
        Assert.Equal(expected, SecretPatterns.Redact(text));
    }
}
