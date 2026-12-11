namespace Apss.Worker.Config;

public sealed record Secrets(string ClaudeOAuthToken, string GitHubToken)
{
    public override string ToString() => "Secrets(***)";
}
