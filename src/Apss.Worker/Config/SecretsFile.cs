namespace Apss.Worker.Config;

public static class SecretsFile
{
    private const string ClaudeKey = "CLAUDE_CODE_OAUTH_TOKEN";
    private const string GitHubKey = "APSS_GITHUB_TOKEN";

    private const UnixFileMode GroupOrOther =
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    public static Secrets Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Secrets file '{path}' does not exist.");
        }

        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The secrets file mode can only be checked on Unix.");
        }

        if ((File.GetUnixFileMode(path) & GroupOrOther) != 0)
        {
            throw new InvalidOperationException(
                $"Secrets file '{path}' is accessible by group or others. Run chmod 600 '{path}'.");
        }

        var values = Parse(File.ReadLines(path));
        return new Secrets(Require(values, ClaudeKey, path), Require(values, GitHubKey, path));
    }

    private static Dictionary<string, string> Parse(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            var separator = line.IndexOf('=');
            if (line.Length == 0 || line[0] == '#' || separator < 0)
            {
                continue;
            }

            values[line[..separator].Trim()] = Unquote(line[(separator + 1)..].Trim());
        }

        return values;
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

    private static string Require(Dictionary<string, string> values, string key, string path) =>
        values.TryGetValue(key, out var value) && value.Length > 0
            ? value
            : throw new InvalidOperationException($"Secrets file '{path}' has no value for {key}.");
}
