using Cade.Application.Outbox.Dispatch;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Errors;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Outbox.Items;

public sealed class ItemActionRunner(
    IItemHost items, IRepositoryCopyStore copy, TimeProvider time, ILogger<ItemActionRunner> logger)
{
    public async Task<OutboxResult> RunAsync(IOutboxHandler handler, OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var item = action.Item
            ?? throw new InvalidOperationException($"Outbox action {action.IdempotencyKey} belongs to no item.");

        OutboxResult result;
        try
        {
            if (action.Waited > ItemActionLimits.MaxWait)
            {
                throw new OutboxRefusedException(ItemRefusals.WaitedTooLong);
            }

            result = await handler.ExecuteAsync(action, secrets, ct);
        }
        catch (EnvironmentException exception) when (exception is not TransientException)
        {
            await ReadAgainAsync(action.IdempotencyKey, item, secrets, ct);
            throw;
        }

        await ReadAgainAsync(action.IdempotencyKey, item, secrets, ct);
        return result;
    }

    private async Task ReadAgainAsync(string key, RepositoryItemId item, SecretSet secrets, CancellationToken ct)
    {
        try
        {
            var readAt = time.GetUtcNow();
            if (await items.FindItemAsync(item, secrets, ct) is { } found)
            {
                await copy.RecordItemAsync(item.Repository, found, readAt, ct);
            }
            else
            {
                await copy.RemoveItemAsync(item, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.ItemRefreshFailed(logger: logger, key: key, message: secrets.Redact(exception.Message));
        }
    }
}
