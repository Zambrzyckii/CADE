using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.PullRequests;

public sealed class MergePullRequestHandler(IItemHost items, IRepositoryHost host, IDeliveryLedger deliveries) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.MergePullRequest;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (MergePullRequestPayload)action.Payload;
        var item = await items.FindItemAsync(payload.Item, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (item is not { Kind: RepositoryItemKind.PullRequest, PullRequest: { } detail })
        {
            throw new OutboxRefusedException(ItemRefusals.NotAPullRequest);
        }

        if (item.State == RepositoryItemState.Merged && detail.Head == payload.Head)
        {
            return new OutboxResult.Done();
        }

        if (item.State != RepositoryItemState.Open)
        {
            throw new OutboxRefusedException(ItemRefusals.NoLongerOpen);
        }

        await EnsureOpenedByTheTokenAsync(item.Author, secrets, ct);
        EnsureStillAsShown(detail, payload);
        await EnsureNotHeldAsync(payload.Item, ct);
        await EnsureChecksAllowAsync(payload, secrets, ct);
        await MergeAsync(payload, secrets, ct);

        return new OutboxResult.Done();
    }

    private static void EnsureStillAsShown(PullRequestDetail detail, MergePullRequestPayload payload)
    {
        if (detail.IsDraft)
        {
            throw new OutboxRefusedException(ItemRefusals.Draft);
        }

        if (detail.Head != payload.Head)
        {
            throw new OutboxRefusedException(ItemRefusals.HeadMoved);
        }

        if (!string.Equals(detail.BaseBranch, payload.BaseBranch, StringComparison.Ordinal))
        {
            throw new OutboxRefusedException(ItemRefusals.BaseChanged);
        }
    }

    private static string? RefusalFor(CommitChecksStatus checks) => checks switch
    {
        CommitChecksStatus.None => null,
        CommitChecksStatus.Passed => null,
        CommitChecksStatus.Failed => ItemRefusals.ChecksFailed,
        CommitChecksStatus.Running => ItemRefusals.ChecksRunning,
        _ => throw new ArgumentOutOfRangeException(nameof(checks), checks, null),
    };

    private async Task EnsureOpenedByTheTokenAsync(HostUser author, SecretSet secrets, CancellationToken ct)
    {
        var account = await host.IdentityAsync(secrets, ct);
        if (author.Id != account.Id)
        {
            throw new OutboxRefusedException(ItemRefusals.OtherAccount);
        }
    }

    private async Task EnsureNotHeldAsync(RepositoryItemId item, CancellationToken ct)
    {
        var number = new PullRequestNumber(item.Number.Value);
        var state = await deliveries.FindTaskStateAsync(item.Repository, number, ct);
        if (PullRequestHolds.HeldByCade(state))
        {
            throw new OutboxRefusedException(ItemRefusals.CadeWorks);
        }
    }

    private async Task EnsureChecksAllowAsync(MergePullRequestPayload payload, SecretSet secrets, CancellationToken ct)
    {
        CommitChecksStatus checks;
        try
        {
            checks = await items.ChecksOfAsync(payload.Item.Repository, payload.Head, secrets, ct);
        }
        catch (UnavailableException)
        {
            throw new OutboxRefusedException(ItemRefusals.ChecksNotRead);
        }

        if (RefusalFor(checks) is { } refusal)
        {
            throw new OutboxRefusedException(refusal);
        }
    }

    private async Task MergeAsync(MergePullRequestPayload payload, SecretSet secrets, CancellationToken ct)
    {
        try
        {
            await items.MergePullRequestAsync(payload.Item, payload.Head, secrets, ct);
        }
        catch (StateChangedException exception)
        {
            throw new OutboxRefusedException($"{ItemRefusals.GitHubRefused} {exception.Message}");
        }
    }
}
