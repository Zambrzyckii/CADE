namespace Cade.Adapters.GitHub;

public sealed class GitHubOptions
{
    public string CloneUrlTemplate { get; set; } = "https://github.com/{0}.git";

    public string ApiBaseUrl { get; set; } = "https://api.github.com/";
}
