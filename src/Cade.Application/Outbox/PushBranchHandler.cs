using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;

namespace Cade.Application.Outbox;

public sealed class PushBranchHandler(IWorkspaceGit git, IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PushBranch;

    // A refused fast-forward push means the remote branch holds a commit CADE does not have, and no retry changes that.
    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PushBranchPayload)action.Payload;
        try
        {
            await git.PushBranchAsync(
                new Workspace(payload.Workspace, payload.Branch, payload.BaseCommit),
                payload.Commit,
                host.PushTarget(payload.Repository, secrets),
                payload.FastForwardOnly,
                ct);
        }
        catch (PushRejectedException refused) when (payload.FastForwardOnly)
        {
            throw new OutboxRefusedException(refused.Message);
        }

        return new OutboxResult.Done();
    }
}
