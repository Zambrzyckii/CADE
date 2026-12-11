using Cade.Application.Delivery;
using Cade.Domain.Secrets;
using Cade.Worker.Delivery;
using Cade.Worker.Git;
using LibGit2Sharp;

namespace Cade.Tests.Delivery;

public sealed class CommitSecretScanTests : IDisposable
{
    private static readonly Signature Author =
        new("Owner", "owner@example.invalid", new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private static readonly IReadOnlyList<SecretNeedle> Needles = SecretScanPolicy.NeedlesFor(new SecretSet(
    [
        new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), "test-claude-token"),
        new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "test-github-token"),
    ]));

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _mirrors = new();
    private readonly TempDir _workspaces = new();
    private readonly Workspace _workspace;

    public CommitSecretScanTests()
    {
        var mirrorPath = new RepoMirror(_mirrors.Path).EnsureUpToDate(_source.Path, "acme/widgets");
        _workspace = Workspaces.Create(mirrorPath, _workspaces.Path, "t1", "main", "r1");
    }

    public void Dispose()
    {
        _workspaces.Dispose();
        _mirrors.Dispose();
        _source.Dispose();
    }

    private string CommitFile(string file, string content)
    {
        File.WriteAllText(Path.Combine(_workspace.Path, file), content);
        return WorkspaceCommitter.CommitAll(_workspace, "Do the task", Author)!;
    }

    [Fact]
    public void Token_value_in_a_new_file_is_found()
    {
        var sha = CommitFile("notes.txt", "token is test-claude-token ok");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", CommitSecretScan.Find(_workspace, sha, Needles)?.Label);
    }

    [Fact]
    public void Sk_ant_pattern_in_a_modified_file_is_found()
    {
        var sha = CommitFile("README.md", "initial sk-ant-abc");

        Assert.Equal("sk-ant- pattern", CommitSecretScan.Find(_workspace, sha, Needles)?.Label);
    }

    [Fact]
    public void Token_value_in_a_file_name_is_found()
    {
        var sha = CommitFile("notes-test-github-token.txt", "clean content");

        Assert.Equal("CADE_GITHUB_TOKEN", CommitSecretScan.Find(_workspace, sha, Needles)?.Label);
    }

    [Fact]
    public void Token_value_in_a_directory_name_is_found()
    {
        Directory.CreateDirectory(Path.Combine(_workspace.Path, "test-claude-token"));
        var sha = CommitFile(Path.Combine("test-claude-token", "notes.txt"), "clean content");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", CommitSecretScan.Find(_workspace, sha, Needles)?.Label);
    }

    [Fact]
    public void Clean_commit_returns_null()
    {
        var sha = CommitFile("README.md", "changed");

        Assert.Null(CommitSecretScan.Find(_workspace, sha, Needles));
    }
}
