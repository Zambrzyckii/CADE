using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Application.Ports.Panel;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Panel.Api.Commands;
using Cade.Panel.Api.Decisions;
using Cade.Panel.Api.ItemActions;

namespace Cade.Panel.Api.Repositories;

internal static class RepositoriesEndpoints
{
    public const int ItemsListed = 500;
    private const string IssuesList = "issues";
    private const string PullRequestsList = "pulls";
    private const string OpenState = "open";
    private const string ClosedState = "closed";

    public static async Task<RepositoriesResponseDto> RepositoriesAsync(
        IRepositoryCopyQueries copyQueries, IPanelQueries queries, CancellationToken ct)
    {
        var copies = await copyQueries.ListRepositoriesAsync(ct);
        var waiting = await queries.ListWaitingAsync(ct);
        RepositoryId[] waitingIn = [.. waiting.Select(RepositoryOf)];

        var lines = copies.Select(copy => RepositoryLineDto.For(copy, waitingIn.Count(other => IsSame(other, copy.Repository))));
        return new RepositoriesResponseDto([.. lines]);
    }

    public static async Task<IResult> ListAsync(
        string owner, string name, string list, string state, IRepositoryCopyQueries copyQueries, IPanelQueries queries,
        CancellationToken ct)
    {
        if (KindOf(list) is not { } kind || IsOpen(state) is not { } open || ParsedRepository(owner, name) is not { } repository)
        {
            return Results.NotFound();
        }

        var copies = await copyQueries.ListRepositoriesAsync(ct);
        if (!copies.Any(copy => IsSame(copy.Repository, repository)))
        {
            return Results.NotFound();
        }

        var items = await copyQueries.ListItemsAsync(repository, kind, open, ItemsListed + 1, ct);
        CopiedItem[] listed = [.. items.Take(ItemsListed)];
        var tasks = await TasksOfAsync(queries, listed, ct);

        var lines = listed.Select(item => ItemLineDto.For(item, TaskOf(item, tasks)));
        return Results.Ok(new ItemsResponseDto([.. lines], Cut: items.Count > ItemsListed));
    }

    public static async Task<IResult> ItemAsync(
        string owner, string name, int number, IRepositoryCopyQueries copyQueries, IPanelQueries queries,
        ICommandQueries commandQueries, TimeProvider time, CancellationToken ct)
    {
        if (ParsedRepository(owner, name) is not { } repository)
        {
            return Results.NotFound();
        }

        var id = new RepositoryItemId(repository, new IssueNumber(number));
        if (await copyQueries.FindItemAsync(id, ct) is not { } detail)
        {
            return Results.NotFound();
        }

        var tasks = await TasksOfAsync(queries, [detail.Item], ct);
        var task = TaskOf(detail.Item, tasks);
        var sent = await copyQueries.LastSentAsync([detail.Item.Id], ct);
        var decision = task is null ? null : await queries.FindOpenMergeDecisionAsync(task.Key, ct);
        var now = time.GetUtcNow();
        var commands = task is null ? null : await CommandsOfAsync(commandQueries, task, now, ct);

        var offer = ItemOffer.Of(detail.Item, task, decision, sent.GetValueOrDefault(detail.Item.Id), now);
        return Results.Ok(ItemResponseDto.For(detail, task, offer, commands));
    }

    internal static RepositoryId? ParsedRepository(string owner, string name)
    {
        try
        {
            return RepositoryId.Parse($"{owner}/{name}");
        }
        catch (InvalidInputException)
        {
            return null;
        }
    }

    internal static async Task<IReadOnlyDictionary<TaskKey, TaskRow>> TasksOfAsync(
        IPanelQueries queries, IReadOnlyList<CopiedItem> items, CancellationToken ct)
    {
        TaskKey[] keys = [.. items.Select(item => item.Task).OfType<TaskKey>().Distinct()];
        var tasks = await queries.ListTasksAmongAsync(keys, ct);
        return tasks.ToDictionary(task => task.Key);
    }

    internal static TaskRow? TaskOf(CopiedItem item, IReadOnlyDictionary<TaskKey, TaskRow> tasks) =>
        item.Task is { } key ? tasks.GetValueOrDefault(key) : null;

    private static RepositoryId RepositoryOf(WaitingItem item) =>
        item is WaitingItem.Finding finding ? finding.Repository : WaitingCards.TaskOf(item)!.Repository;

    private static bool IsSame(RepositoryId one, RepositoryId other) =>
        string.Equals(one.Value, other.Value, StringComparison.OrdinalIgnoreCase);

    private static RepositoryItemKind? KindOf(string list) => list switch
    {
        IssuesList => RepositoryItemKind.Issue,
        PullRequestsList => RepositoryItemKind.PullRequest,
        _ => null,
    };

    private static bool? IsOpen(string state) => state switch
    {
        OpenState => true,
        ClosedState => false,
        _ => null,
    };

    private static async Task<CommandOfferDto?> CommandsOfAsync(
        ICommandQueries commandQueries, TaskRow task, DateTimeOffset now, CancellationToken ct)
    {
        var sent = await commandQueries.LastSentAsync([task.Key], ct);
        return CommandOffer.Of(task, sent.GetValueOrDefault(task.Key), now);
    }
}
