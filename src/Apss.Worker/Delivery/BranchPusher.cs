using Apss.Worker.Git;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;

namespace Apss.Worker.Delivery;

public sealed class BranchPusher(CredentialsHandler? credentials)
{
    private const string SourceName = "workspace";
    private const string TargetName = "origin";

    public void Push(Workspace workspace, string remoteUrl)
    {
        AgentRefs.EnsureAgentRef(workspace.Branch);
        Workspaces.OpenVerified(workspace).Dispose();

        var refspec = $"+refs/heads/{workspace.Branch}:refs/heads/{workspace.Branch}";
        var scratch = Directory.CreateTempSubdirectory("apss-push-");
        try
        {
            Repository.Init(scratch.FullName, isBare: true);
            using var repo = new Repository(scratch.FullName);
            repo.Network.Remotes.Add(SourceName, workspace.Path);
            Commands.Fetch(repo, SourceName, [refspec], new FetchOptions(), null);
            var remote = repo.Network.Remotes.Add(TargetName, remoteUrl);
            repo.Network.Push(remote, refspec, new PushOptions { CredentialsProvider = credentials });
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }
}
