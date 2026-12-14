using Cade.Application.Delivery;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class BranchPusher
{
    private const string TargetName = "origin";

    public static void Push(
        OwnedGitDirectory owned, Workspace workspace, CommitId commit, RemoteTarget target, bool fastForwardOnly, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var repo = owned.Repository;
        var branchRef = "refs/heads/" + workspace.Branch.Value;
        if (repo.Refs[branchRef]?.ResolveToDirectReference().TargetIdentifier != commit.Value)
        {
            throw new InvalidOperationException($"Branch '{workspace.Branch.Value}' is not at commit '{commit.Value}'.");
        }

        var refspec = $"{(fastForwardOnly ? "" : "+")}{branchRef}:{branchRef}";
        if (repo.Network.Remotes[TargetName] is not null)
        {
            repo.Network.Remotes.Remove(TargetName);
        }

        var remote = repo.Network.Remotes.Add(TargetName, target.Url.Value);
        var rejections = new List<string>();
        var messages = new List<string>();
        var options = new PushOptions
        {
            CredentialsProvider = CredentialsFor(target.Credentials),
            OnPushTransferProgress = (_, _, _) => !ct.IsCancellationRequested,
            OnPushStatusError = error =>
            {
                rejections.Add($"{error.Reference}: {error.Message}");
                // The message can name the ref, and a branch name may itself contain "fast-forward".
                messages.Add(error.Message.Replace(workspace.Branch.Value, "", StringComparison.Ordinal));
            }
        };
        try
        {
            repo.Network.Push(remote, refspec, options);
            if (rejections.Count > 0)
            {
                throw fastForwardOnly && messages.Any(IsNonFastForward)
                    ? NotFastForward(workspace)
                    : new PushRejectedException($"The remote rejected the push ({string.Join(", ", rejections)}).");
            }
        }
        catch (NonFastForwardException) when (fastForwardOnly)
        {
            throw NotFastForward(workspace);
        }
        catch (UserCancelledException) when (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw;
        }
        finally
        {
            repo.Network.Remotes.Remove(TargetName);
        }
    }

    private static bool IsNonFastForward(string rejection) =>
        rejection.Contains("fast-forward", StringComparison.OrdinalIgnoreCase)
        || rejection.Contains("fastforward", StringComparison.OrdinalIgnoreCase);

    private static PushRejectedException NotFastForward(Workspace workspace) =>
        new($"The remote refused a push of {workspace.Branch.Value} that is not a fast-forward.");

    private static CredentialsHandler? CredentialsFor(RemoteCredentials? credentials) =>
        credentials is null
            ? null
            : (_, _, _) => new UsernamePasswordCredentials { Username = credentials.Username, Password = credentials.Password.Value };
}
