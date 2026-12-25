using Cade.Application.Delivery;
using Cade.Application.Outbox;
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
        OwnedGitDirectory owned, Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var repo = owned.Repository;
        var branchRef = "refs/heads/" + workspace.Branch.Value;
        if (repo.Refs[branchRef]?.ResolveToDirectReference().TargetIdentifier != commit.Value)
        {
            throw new StateChangedException($"Branch '{workspace.Branch.Value}' is not at commit '{commit.Value}'.");
        }

        var refspec = mode switch
        {
            PushMode.Force => $"+{branchRef}:{branchRef}",
            PushMode.FastForward => $"{branchRef}:{branchRef}",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown push mode."),
        };
        if (repo.Network.Remotes[TargetName] is not null)
        {
            repo.Network.Remotes.Remove(TargetName);
        }

        var remote = repo.Network.Remotes.Add(TargetName, target.Url.Value);
        var credentials = CredentialsFor(target.Credentials);
        string? rejection = null;
        var options = new PushOptions
        {
            CredentialsProvider = credentials,
            OnPushTransferProgress = (_, _, _) => !ct.IsCancellationRequested,
            OnPushStatusError = error =>
            {
                rejection = $"{error.Reference}: {error.Message}";
            }
        };
        try
        {
            if (mode == PushMode.FastForward)
            {
                RefuseUnlessFastForward(owned, remote, credentials, workspace.Branch, commit);
                ct.ThrowIfCancellationRequested();
            }

            repo.Network.Push(remote, refspec, options);
            if (rejection is not null)
            {
                throw new PushRejectedException($"The remote rejected the push ({rejection}).");
            }
        }
        catch (NonFastForwardException refused)
        {
            throw new PushRejectedException($"The remote rejected the push ({branchRef}: {refused.Message}).");
        }
        finally
        {
            repo.Network.Remotes.Remove(TargetName);
        }
    }

    private static CredentialsHandler? CredentialsFor(RemoteCredentials? credentials) =>
        credentials is null
            ? null
            : (_, _, _) =>
                new UsernamePasswordCredentials { Username = credentials.Username, Password = credentials.Password.Value };

    /// <summary>
    /// Reads the tip from the refs the remote advertises, without a fetch, so the git directory does not change.
    /// The git directory holds the whole history of the commit, so a tip it does not hold is not in that history.
    /// </summary>
    private static void RefuseUnlessFastForward(
        OwnedGitDirectory owned, Remote remote, CredentialsHandler? credentials, AgentBranch branch, CommitId commit)
    {
        var repo = owned.Repository;
        var advertised = credentials is null
            ? repo.Network.ListReferences(remote)
            : repo.Network.ListReferences(remote, credentials);
        var tip = advertised
            .FirstOrDefault(reference => reference.CanonicalName == "refs/heads/" + branch.Value)
            ?.ResolveToDirectReference().TargetIdentifier;
        if (tip is null)
        {
            return;
        }

        if (repo.Lookup<Commit>(tip) is null || !CommitComparer.IsAncestor(owned, CommitId.Parse(tip), commit))
        {
            throw new PushRejectedException($"{branch.Value} is not a fast-forward of {tip}");
        }
    }
}
