using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Secrets;
using Cade.Domain.Errors;

namespace Cade.Tests.Shared;

[SupportedOSPlatform("linux")]
public sealed class SecretsParsingAgreementTests : IDisposable
{
    private const int Seed = 20261212;
    private const int FileCount = 150;
    private const int MaxReported = 20;
    private const string TokenCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._/+-";

    private static readonly string[] Keys = ["A_KEY", "B_KEY", "CLAUDE_CODE_OAUTH_TOKEN", "CADE_GITHUB_TOKEN"];

    private static readonly HashSet<string> RegisteredKeys =
        [ClaudeCodeSecretKeys.OAuthToken.Value, GitHubSecretKeys.Token.Value];

    private const string ShellScript = """
        . "$1/scripts/lib/secrets.sh"
        for ((i = 0; i < $3; i++)); do
          file="$2/$i.env"
          for key in A_KEY B_KEY CLAUDE_CODE_OAUTH_TOKEN CADE_GITHUB_TOKEN; do
            out=$(read_secret "$file" "$key"); code=$?
            printf 'K %s %s %s %s\n' "$i" "$key" "$code" "$(printf '%s' "$out" | base64 -w0)"
          done
          out=$(repeated_secret_key "$file" CLAUDE_CODE_OAUTH_TOKEN CADE_GITHUB_TOKEN); code=$?
          printf 'R %s %s %s\n' "$i" "$code" "$(printf '%s' "$out" | base64 -w0)"
        done
        """;

    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Script_and_worker_read_generated_files_alike()
    {
        var random = new Random(Seed);
        var contents = Enumerable.Range(0, FileCount).Select(_ => GenerateFile(random)).ToList();
        for (var index = 0; index < contents.Count; index++)
        {
            var path = PathOf(index);
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(contents[index]));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var script = await RunShellAsync();

        var mismatches = new List<string>();
        for (var index = 0; index < contents.Count; index++)
        {
            CompareFile(index, contents[index], script, mismatches);
        }

        Assert.True(
            mismatches.Count == 0,
            $"{mismatches.Count} mismatches between scripts/lib/secrets.sh and the worker, the first {Math.Min(mismatches.Count, MaxReported)} follow.\n"
            + string.Join("\n", mismatches.Take(MaxReported)));
    }

    private string PathOf(int index) => Path.Combine(_dir.Path, index.ToString(CultureInfo.InvariantCulture) + ".env");

    private void CompareFile(int index, string content, ShellOutput script, List<string> mismatches)
    {
        var path = PathOf(index);
        var pairs = SecretsFileParser.Parse(File.ReadLines(path)).ToList();

        foreach (var key in Keys)
        {
            var values = pairs.Where(pair => pair.Key == key).Select(pair => pair.Value).ToList();
            var expected = values.Count >= 2 ? (Code: 3, Value: "")
                : values.Count == 1 && values[0].Length > 0 ? (Code: 0, Value: values[0])
                : (Code: 1, Value: "");
            var actual = script.Reads.TryGetValue((index, key), out var read) ? read : (Code: -1, Value: "<no output>");
            if (actual != expected)
            {
                mismatches.Add(
                    Describe(index, content, $"read_secret {key}", actual.Code, actual.Value, expected.Code, expected.Value));
            }
        }

        var firstLines = new Dictionary<string, int>(StringComparer.Ordinal);
        var repeat = pairs.FirstOrDefault(entry => !firstLines.TryAdd(entry.Key, entry.Line));
        var registered = repeat is not null && RegisteredKeys.Contains(repeat.Key);
        var helper = script.Repeated.TryGetValue(index, out var found) ? found : (Code: -1, Value: "<no output>");
        var oracle = repeat is null
            ? (Code: 1, Value: "")
            : (Code: 0, Value: $"{firstLines[repeat.Key]} {repeat.Line}" + (registered ? $" {repeat.Key}" : ""));
        if (helper != oracle)
        {
            mismatches.Add(Describe(index, content, "repeated_secret_key", helper.Code, helper.Value, oracle.Code, oracle.Value));
        }

        var expectedMessage = repeat is null ? ""
            : registered ? $"Secrets file '{path}' sets {repeat.Key} more than once."
            : $"Secrets file '{path}' sets the same key on lines {firstLines[repeat.Key]} and {repeat.Line}.";
        var thrown = RepeatedMessageOf(path);
        if (thrown != expectedMessage)
        {
            mismatches.Add(Describe(
                index, content, "store message against repeated_secret_key",
                oracle.Code, expectedMessage, thrown.Length > 0 ? 0 : 1, thrown));
        }
    }

    private static string RepeatedMessageOf(string path)
    {
        var store = new SecretsFileStore(path, [new(ClaudeCodeSecretKeys.OAuthToken), new(GitHubSecretKeys.Token)]);
        try
        {
            store.Read();
            return "";
        }
        catch (InvalidInputException error) when (error.Message.EndsWith(" more than once.", StringComparison.Ordinal)
            || error.Message.Contains("sets the same key on lines", StringComparison.Ordinal))
        {
            return error.Message;
        }
        catch (InvalidInputException)
        {
            return "";
        }
    }

    private static string Describe(
        int index, string content, string what, int scriptCode, string scriptValue, int workerCode, string workerValue) =>
        $"seed {Seed}, file {index}, {what}\n"
        + $"  content: {Visible(content)}\n"
        + $"  script: exit {scriptCode}, value '{Visible(scriptValue)}'\n"
        + $"  worker: exit {workerCode}, value '{Visible(workerValue)}'";

    private static string Visible(string text) =>
        text.Replace("\uFEFF", "\\uFEFF").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

    private async Task<ShellOutput> RunShellAsync()
    {
        var start = new ProcessStartInfo("bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(ShellScript);
        start.ArgumentList.Add("bash");
        start.ArgumentList.Add(RepositoryRoot.Path);
        start.ArgumentList.Add(_dir.Path);
        start.ArgumentList.Add(FileCount.ToString(CultureInfo.InvariantCulture));

        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        _ = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);
        return ShellOutput.Parse(await output);
    }

    private static string GenerateFile(Random random)
    {
        var lineEnding = random.Next(2) == 0 ? "\n" : "\r\n";
        var lines = Enumerable.Range(0, random.Next(9)).Select(_ => GenerateLine(random)).ToList();
        var bom = random.Next(4) == 0 ? "\uFEFF" : "";
        var endsWithLineEnding = random.Next(2) == 0 && lines.Count > 0;
        return bom + string.Join(lineEnding, lines) + (endsWithLineEnding ? lineEnding : "");
    }

    private static string GenerateLine(Random random)
    {
        return random.Next(10) switch
        {
            0 => Whitespace(random),
            1 => Whitespace(random) + "#" + Pick(random, "", " note", " A_KEY=x", "="),
            2 => Whitespace(random) + Pick(random, "A_KEY", "just text", "\"quoted\""),
            _ => Whitespace(random) + Pick(random, Keys) + Whitespace(random) + "=" + Whitespace(random)
                + Value(random) + Whitespace(random),
        };
    }

    private static string Value(Random random) => random.Next(12) switch
    {
        0 => "",
        1 => Token(random),
        2 => "a b",
        3 => Pick(random, "a=b", "=x", "x="),
        4 => "a#b",
        5 => "\"" + Token(random) + "\"",
        6 => "\"\"",
        7 => "\" a b \"",
        8 => "\"" + Token(random),
        9 => Token(random) + "\"",
        _ => "\"",
    };

    private static string Token(Random random) =>
        new(Enumerable.Range(0, random.Next(1, 13)).Select(_ => TokenCharacters[random.Next(TokenCharacters.Length)]).ToArray());

    private static string Whitespace(Random random) =>
        new(Enumerable.Range(0, random.Next(3)).Select(_ => random.Next(2) == 0 ? ' ' : '\t').ToArray());

    private static string Pick(Random random, params string[] options) => options[random.Next(options.Length)];

    private sealed class ShellOutput
    {
        public Dictionary<(int Index, string Key), (int Code, string Value)> Reads { get; } = [];

        public Dictionary<int, (int Code, string Value)> Repeated { get; } = [];

        public static ShellOutput Parse(string stdout)
        {
            var output = new ShellOutput();
            foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(' ');
                if (parts[0] == "K" && parts.Length == 5)
                {
                    output.Reads[(int.Parse(parts[1], CultureInfo.InvariantCulture), parts[2])] =
                        (int.Parse(parts[3], CultureInfo.InvariantCulture), Decode(parts[4]));
                }
                else if (parts[0] == "R" && parts.Length == 4)
                {
                    output.Repeated[int.Parse(parts[1], CultureInfo.InvariantCulture)] =
                        (int.Parse(parts[2], CultureInfo.InvariantCulture), Decode(parts[3]));
                }
            }

            return output;
        }

        private static string Decode(string base64) => Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }
}
