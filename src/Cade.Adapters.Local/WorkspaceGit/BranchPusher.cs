using Cade.Application.Delivery;
using Cade.Domain.Errors;
using Cade.Domain.Workspaces;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class BranchPusher
{
    private const string SourceName = "workspace";
    private const string TargetName = "origin";

    public static void Push(VerifiedWorkspaceRepository verified, Workspace workspace, RemoteTarget target)
    {
        var refspec = $"+refs/heads/{workspace.Branch.Value}:refs/heads/{workspace.Branch.Value}";
        var scratch = Directory.CreateTempSubdirectory("cade-push-");
        try
        {
            Repository.Init(scratch.FullName, isBare: true);
            using var repo = new Repository(scratch.FullName);
            repo.Network.Remotes.Add(SourceName, workspace.Location.Value);
            Commands.Fetch(repo, SourceName, [refspec], new FetchOptions(), null);
            var remote = repo.Network.Remotes.Add(TargetName, target.Url.Value);
            var rejections = new List<string>();
            var options = new PushOptions
            {
                CredentialsProvider = CredentialsFor(target.Credentials),
                OnPushStatusError = error => rejections.Add($"{error.Reference}: {error.Message}")
            };
            repo.Network.Push(remote, refspec, options);
            if (rejections.Count > 0)
            {
                throw new PushRejectedException($"The remote rejected the push ({string.Join(", ", rejections)}).");
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private static CredentialsHandler? CredentialsFor(RemoteCredentials? credentials) =>
        credentials is null
            ? null
            : (_, _, _) => new UsernamePasswordCredentials { Username = credentials.Username, Password = credentials.Password.Value };
}
