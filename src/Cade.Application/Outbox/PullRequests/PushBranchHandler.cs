using Cade.Application.Outbox.Dispatch;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;

namespace Cade.Application.Outbox.PullRequests;

public sealed class PushBranchHandler(IWorkspaceGit git, IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PushBranch;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PushBranchPayload)action.Payload;
        await git.PushBranchAsync(
            new Workspace(payload.Workspace, payload.Branch, payload.BaseCommit),
            payload.Commit,
            host.PushTarget(payload.Repository, secrets),
            payload.Mode,
            ct);
        return new OutboxResult.Done();
    }
}
