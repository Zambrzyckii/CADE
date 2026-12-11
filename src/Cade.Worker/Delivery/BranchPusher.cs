using Cade.Domain.Repositories;
using Cade.Worker.Git;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;

namespace Cade.Worker.Delivery;

public sealed class BranchPusher(CredentialsHandler? credentials)
{
    private const string SourceName = "workspace";
    private const string TargetName = "origin";

    public void Push(Workspace workspace, string remoteUrl)
    {
        AgentBranch.Parse(workspace.Branch);
        Workspaces.OpenVerified(workspace).Dispose();

        var refspec = $"+refs/heads/{workspace.Branch}:refs/heads/{workspace.Branch}";
        var scratch = Directory.CreateTempSubdirectory("cade-push-");
        try
        {
            Repository.Init(scratch.FullName, isBare: true);
            using var repo = new Repository(scratch.FullName);
            repo.Network.Remotes.Add(SourceName, workspace.Path);
            Commands.Fetch(repo, SourceName, [refspec], new FetchOptions(), null);
            var remote = repo.Network.Remotes.Add(TargetName, remoteUrl);
            var rejections = new List<string>();
            var options = new PushOptions
            {
                CredentialsProvider = credentials,
                OnPushStatusError = error => rejections.Add($"{error.Reference}: {error.Message}")
            };
            repo.Network.Push(remote, refspec, options);
            if (rejections.Count > 0)
            {
                throw new InvalidOperationException($"The remote rejected the push ({string.Join(", ", rejections)}).");
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }
}
