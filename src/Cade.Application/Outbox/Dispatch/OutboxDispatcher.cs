using System.Diagnostics;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Tasks;
using Cade.Application.Telemetry;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Outbox.Dispatch;

public sealed class OutboxDispatcher(
    IOutboxStore store, IEnumerable<IOutboxHandler> handlers, ISecretStore secrets, IWorkspaceStore workspaces,
    ItemActionRunner items, ILogger<OutboxDispatcher> logger)
{
    private readonly Dictionary<OutboxActionType, IOutboxHandler> _handlers = handlers.ToDictionary(handler => handler.Type);

    public async Task<bool> DispatchOnceAsync(CancellationToken ct)
    {
        await using var claim = await store.ClaimNextAsync(ct);
        if (claim is null)
        {
            return false;
        }

        using var span = Spans.StartDelivery(claim.Action);
        return await Spans.InsideAsync(span, () => DispatchWithinSpanAsync(claim, span, ct), ct);
    }

    private async Task<bool> DispatchWithinSpanAsync(IOutboxClaim claim, Activity? span, CancellationToken ct)
    {
        var action = claim.Action;
        if (!_handlers.TryGetValue(action.Type, out var handler))
        {
            var error = $"no handler for {action.Type.KeyName}";
            Log.OutboxActionFailed(logger, action.IdempotencyKey, action.Tries + 1, error);
            await claim.FailAsync(error, null, ct);
            Spans.FailDelivery(span, null);
            return true;
        }

        if (!secrets.TryRead(out var loaded, out var failure))
        {
            var error = SecretSet.Empty.Redact(failure);
            Log.OutboxActionFailed(logger, action.IdempotencyKey, action.Tries + 1, error);
            var retryAfter = OutboxRetryPolicy.RetryAfter(action.Tries, action.MaxTries);
            await claim.FailAsync(error, retryAfter, ct);
            Spans.FailDelivery(span, retryAfter);
            return true;
        }

        OutboxResult result;
        try
        {
            result = action.Item is null
                ? await handler.ExecuteAsync(action, loaded, ct)
                : await items.RunAsync(handler, action, loaded, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var error = loaded.Redact(exception.Message);
            switch (exception)
            {
                case TransientException:
                case not EnvironmentException:
                    Log.OutboxActionFailed(logger, action.IdempotencyKey, action.Tries + 1, error);
                    var retryAfter = OutboxRetryPolicy.RetryAfter(action.Tries, action.MaxTries);
                    await claim.FailAsync(error, retryAfter, ct);
                    Spans.FailDelivery(span, retryAfter);
                    break;
                default:
                    Log.OutboxActionRefused(logger: logger, key: action.IdempotencyKey, error: error);
                    await claim.FailAsync(error, null, ct);
                    Spans.FailDelivery(span, null);
                    break;
            }

            return true;
        }

        var pushes = await claim.CompleteAsync(result, ct);
        Spans.EndDelivery(span);
        Log.OutboxActionDone(logger, action.IdempotencyKey);
        foreach (var push in pushes)
        {
            Release(new Workspace(push.Workspace, push.Branch, push.BaseCommit));
        }

        return true;
    }

    private void Release(Workspace workspace)
    {
        if (WorkspaceCleanup.TryDeleteGitDirectory(workspaces, workspace) is { } failure)
        {
            Tasks.Log.GitDirectoryReleaseFailed(logger: logger, location: workspace.Location.Value, error: failure);
        }
    }
}
