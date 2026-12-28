using System.Diagnostics;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Items;
using Cade.Application.Panel.Items;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Panel.Api.Repositories;

namespace Cade.Panel.Api.ItemActions;

internal static class ItemActionEndpoints
{
    private const string NotFromPage = "This request did not come from a page of the panel.";
    private const string UnknownKind = "The panel knows no such action.";
    private const string NotOpen = "The copy no longer shows this item as open.";
    private const string AnotherWaits = "Another action waits for this item.";
    private const string NotTakenNow = "The item does not take this now.";
    private const string FirstRequestTaken = "Your first request was already taken, so this one was not sent.";
    private const string FormPurpose = "form";

    public static async Task<IResult> SendAsync(
        string owner, string name, int number, SendActionDto body, IRepositoryCopyQueries copyQueries, IPanelQueries queries,
        IOutboxStore outbox, CancellationToken ct)
    {
        if (!Guid.TryParseExact(body.Form, "D", out var form))
        {
            return Refused(StatusCodes.Status400BadRequest, NotFromPage);
        }

        if (body.Kind is not { } word || !ItemActionKindNames.TryParse(word, out var kind))
        {
            return Refused(StatusCodes.Status400BadRequest, UnknownKind);
        }

        if (RepositoriesEndpoints.ParsedRepository(owner, name) is not { } repository)
        {
            return Results.NotFound();
        }

        var id = new RepositoryItemId(repository, new IssueNumber(number));
        if (await copyQueries.FindItemAsync(id, ct) is not { } detail)
        {
            return Results.NotFound();
        }

        var item = detail.Item;
        var tasks = await RepositoriesEndpoints.TasksOfAsync(queries, [item], ct);
        var sent = await copyQueries.LastSentAsync([item.Id], ct);
        var last = sent.GetValueOrDefault(item.Id);
        var purpose = OutboxPurpose.For(FormPurpose, form);
        var isOffered = ItemOffer.KindsOf(item, RepositoriesEndpoints.TaskOf(item, tasks), last).Contains(kind);
        if (!isOffered && await copyQueries.FindSentAsync(item.Id, ItemActionDrafts.TypeOf(kind), purpose, ct) is null)
        {
            return Refused(StatusCodes.Status409Conflict, RefusalOf(item, last));
        }

        var draft = ItemActionDrafts.Of(kind, body, detail);
        if (draft is ItemActionDraft.Refused refused)
        {
            return Refused(refused.Status, refused.Error);
        }

        var ready = (ItemActionDraft.Ready)draft;
        var action = new PurposedOutboxAction(ready.Type, ready.Payload, purpose);

        // The activity of a request is recorded by nobody, and the worker would drop a delivery under it.
        Activity.Current = null;
        var written = await outbox.EnqueueForItemAsync(item.Id, action, ct);

        return AnswerOf(written);
    }

    private static IResult Refused(int status, string error) => Results.Json(new { error }, statusCode: status);

    private static string RefusalOf(CopiedItem item, SentItemAction? sent)
    {
        if (item.State != RepositoryItemState.Open)
        {
            return NotOpen;
        }

        return sent is SentItemAction.Waiting ? AnotherWaits : NotTakenNow;
    }

    private static IResult AnswerOf(ItemWriteResult written) => written switch
    {
        ItemWriteResult.Written => Results.NoContent(),
        ItemWriteResult.ItemNotOpen => Refused(StatusCodes.Status409Conflict, NotOpen),
        ItemWriteResult.ActionWaiting => Refused(StatusCodes.Status409Conflict, AnotherWaits),
        ItemWriteResult.OtherPayload => Refused(StatusCodes.Status409Conflict, FirstRequestTaken),
        _ => throw new InvalidOperationException($"An action of an item cannot end as {written}."),
    };
}
