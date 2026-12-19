using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Cade.Application.Delivery;
using Cade.Domain.Secrets;

namespace Cade.Tests.Shared;

[SupportedOSPlatform("linux")]
public sealed class TokenPatternAgreementTests : IDisposable
{
    private const string BodyCharacters = "aZ09";
    private const string NonAsciiLetter = "ą";

    private static readonly TimeSpan ScanTimeout = TimeSpan.FromMinutes(1);

    private static readonly string ClassicPrefix = SecretPatterns.GitHubClassicPrefixes.Split('|')[0];

    private static readonly (string Prefix, int MinimumLength)[] Shapes =
    [
        (SecretPatterns.AnthropicKeyPrefix, SecretPatterns.AnthropicKeyMinimumLength),
        .. SecretPatterns.GitHubClassicPrefixes.Split('|').Select(prefix => (prefix, SecretPatterns.GitHubClassicMinimumLength)),
        (SecretPatterns.GitHubFineGrainedPrefix, SecretPatterns.GitHubFineGrainedMinimumLength),
    ];

    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Script_and_worker_agree_on_every_sample_line()
    {
        var secretsFile = Path.Combine(_dir.Path, "secrets.env");
        File.WriteAllText(secretsFile, "CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\nCADE_GITHUB_TOKEN=test-github-token\n");
        var samples = Samples().ToList();

        var mismatches = new List<string>();
        for (var index = 0; index < samples.Count; index++)
        {
            var line = samples[index];
            var transcript = Path.Combine(_dir.Path, index.ToString(CultureInfo.InvariantCulture) + ".txt");
            File.WriteAllText(transcript, line + "\n");
            var (code, output) = Scan(transcript, secretsFile);
            var redacted = SecretPatterns.Redact(line) != line;
            var prefixed = line.Contains(SecretScanPolicy.AnthropicKeyPrefix, StringComparison.Ordinal);
            if (code != (redacted || prefixed ? 1 : 0))
            {
                mismatches.Add(
                    $"  '{line}': script exit {code} ({output}), SecretPatterns.Redact {(redacted ? "changes" : "keeps")} it, "
                    + $"SecretScanPolicy.AnthropicKeyPrefix {(prefixed ? "found" : "absent")}");
            }
        }

        Assert.True(
            mismatches.Count == 0,
            $"{mismatches.Count} of {samples.Count} sample lines disagree between scripts/scan-transcript.sh and the worker, "
            + "which flags a line that SecretPatterns.Redact changes or that holds SecretScanPolicy.AnthropicKeyPrefix.\n"
            + string.Join("\n", mismatches));
    }

    private static IEnumerable<string> Samples()
    {
        foreach (var (prefix, minimum) in Shapes)
        {
            yield return prefix + Body(minimum);
            yield return prefix + Body(minimum - 1);
            yield return prefix;
            yield return "export TOKEN=" + prefix + Body(minimum) + " # from the settings page";
            yield return prefix + Body(minimum / 2) + NonAsciiLetter + Body(minimum - (minimum / 2));
            yield return prefix + Body(minimum - 1) + NonAsciiLetter;
            yield return prefix + Body(minimum) + NonAsciiLetter;
        }

        yield return SecretPatterns.AnthropicKeyPrefix + Repeat("a_-", SecretPatterns.AnthropicKeyMinimumLength);
        yield return SecretPatterns.GitHubFineGrainedPrefix + Repeat("a_", SecretPatterns.GitHubFineGrainedMinimumLength);
        yield return ClassicPrefix + Body(SecretPatterns.GitHubClassicMinimumLength / 2) + "_"
            + Body(SecretPatterns.GitHubClassicMinimumLength / 2);
        yield return SecretPatterns.GitHubFineGrainedPrefix + Body(SecretPatterns.GitHubFineGrainedMinimumLength / 2) + "-"
            + Body(SecretPatterns.GitHubFineGrainedMinimumLength / 2);
        yield return "a plain line of a transcript";
        yield return "two tokens " + SecretPatterns.AnthropicKeyPrefix + Body(SecretPatterns.AnthropicKeyMinimumLength)
            + " and " + SecretPatterns.GitHubFineGrainedPrefix + Body(SecretPatterns.GitHubFineGrainedMinimumLength);
    }

    private static string Body(int length) => Repeat(BodyCharacters, length);

    private static string Repeat(string characters, int length) =>
        new(Enumerable.Range(0, length).Select(index => characters[index % characters.Length]).ToArray());

    private static (int Code, string Output) Scan(string transcript, string secretsFile)
    {
        var start = new ProcessStartInfo("bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(Path.Combine(RepositoryRoot.Path, "scripts", "scan-transcript.sh"));
        start.ArgumentList.Add(transcript);
        start.Environment["Cade__Storage__SecretsFile"] = secretsFile;

        using var process = Process.Start(start)!;
        if (!process.WaitForExit(ScanTimeout))
        {
            process.Kill(entireProcessTree: true);
            return (-1, "timed out");
        }

        return (process.ExitCode, (process.StandardOutput.ReadToEnd() + " " + process.StandardError.ReadToEnd()).Trim());
    }
}
