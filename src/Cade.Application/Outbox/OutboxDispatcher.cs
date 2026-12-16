using Cade.Application.Ports;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Outbox;

public sealed class OutboxDispatcher(
    IOutboxStore store, IEnumerable<IOutboxHandler> handlers, ISecretStore secrets, IWorkspaceStore workspaces,
    ILogger<OutboxDispatcher> logger)
{
    private readonly Dictionary<OutboxActionType, IOutboxHandler> _handlers = handlers.ToDictionary(handler => handler.Type);

    public async Task<bool> DispatchOnceAsync(CancellationToken ct)
    {
        await using var claim = await store.ClaimNextAsync(ct);
        if (claim is null)
        {
            return false;
        }

        var action = claim.Action;
        if (!_handlers.TryGetValue(action.Type, out var handler))
        {
            var error = $"no handler for {action.Type.KeyName}";
            Log.OutboxActionFailed(logger, action.IdempotencyKey, action.Attempts + 1, error);
            await claim.FailAsync(error, null, ct);
            return true;
        }

        var loaded = new SecretSet([]);
        OutboxResult result;
        try
        {
            loaded = secrets.Load();
            result = await handler.ExecuteAsync(action, loaded, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OutboxRefusedException refused)
        {
            var error = loaded.Redact(refused.Message);
            Log.OutboxActionRefused(logger, action.IdempotencyKey, error);
            await claim.FailAsync(error, null, ct);
            return true;
        }
        catch (Exception exception)
        {
            var error = loaded.Redact(exception.Message);
            Log.OutboxActionFailed(logger, action.IdempotencyKey, action.Attempts + 1, error);
            await claim.FailAsync(error, OutboxRetryPolicy.RetryAfter(action.Attempts, action.MaxAttempts), ct);
            return true;
        }

        var pushes = await claim.CompleteAsync(result, ct);
        Log.OutboxActionDone(logger, action.IdempotencyKey);
        foreach (var push in pushes)
        {
            Release(new Workspace(push.Workspace, push.Branch, push.BaseCommit));
        }

        return true;
    }

    private void Release(Workspace workspace)
    {
        try
        {
            workspaces.Release(workspace);
        }
        catch (Exception exception)
        {
            Tasks.Log.GitDirectoryReleaseFailed(logger, workspace.Location.Value, exception.Message);
        }
    }
}
