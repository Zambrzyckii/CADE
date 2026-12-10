using System.Text;
using Apss.Worker.Config;
using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Worker.Delivery;

public static class CommitSecretScan
{
    private const string AnthropicKeyPattern = "sk-ant-";

    public static string? Find(Workspace workspace, string commitSha, Secrets secrets)
    {
        using var repo = Workspaces.OpenVerified(workspace);
        var baseCommit = repo.Lookup<Commit>(workspace.BaseCommit)
            ?? throw new InvalidOperationException($"Base commit '{workspace.BaseCommit}' is missing from the workspace.");
        var commit = repo.Lookup<Commit>(commitSha)
            ?? throw new InvalidOperationException($"Commit '{commitSha}' is missing from the workspace.");

        (string Name, byte[] Needle)[] needles =
        [
            ("CLAUDE_CODE_OAUTH_TOKEN", Encoding.UTF8.GetBytes(secrets.ClaudeOAuthToken)),
            ("APSS_GITHUB_TOKEN", Encoding.UTF8.GetBytes(secrets.GitHubToken)),
            ("sk-ant- pattern", Encoding.UTF8.GetBytes(AnthropicKeyPattern)),
        ];

        foreach (var change in repo.Diff.Compare<TreeChanges>(baseCommit.Tree, commit.Tree))
        {
            if (change.Status == ChangeKind.Deleted)
            {
                continue;
            }

            var inPath = Match(needles, Encoding.UTF8.GetBytes(change.Path))
                ?? (change.Status == ChangeKind.Renamed ? Match(needles, Encoding.UTF8.GetBytes(change.OldPath)) : null);
            if (inPath is not null)
            {
                return inPath;
            }

            if (commit.Tree[change.Path]?.Target is not Blob blob)
            {
                continue;
            }

            if (Match(needles, Read(blob)) is { } inContent)
            {
                return inContent;
            }
        }

        return null;
    }

    private static string? Match((string Name, byte[] Needle)[] needles, byte[] haystack)
    {
        foreach (var (name, needle) in needles)
        {
            if (needle.Length > 0 && haystack.AsSpan().IndexOf(needle) >= 0)
            {
                return name;
            }
        }

        return null;
    }

    private static byte[] Read(Blob blob)
    {
        using var stream = blob.GetContentStream();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
