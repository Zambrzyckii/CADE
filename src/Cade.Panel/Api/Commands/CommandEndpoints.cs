using System.Diagnostics;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Panel;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api.Commands;

internal static class CommandEndpoints
{
    private const string NotFromPage = "This request did not come from a page of the panel.";
    private const string NotTakenNow = "The task does not take this command now.";
    private const string FirstTextTaken = "Your first text was already taken, so this one was not sent.";
    private const string NothingToStop =
        "There is nothing to stop. The task is no longer in work, or it is in a newer attempt.";
    private const string FormPurpose = "form";

    public static async Task<IResult> SendAsync(
        long key, SendCommandDto body, IPanelQueries queries, ICommandQueries commandQueries, IOutboxStore outbox,
        TimeProvider time, CancellationToken ct)
    {
        if (body.Attempt is not { } attempt || !Guid.TryParseExact(body.Form, "D", out var form))
        {
            return Refused(StatusCodes.Status400BadRequest, NotFromPage);
        }

        if (body.Kind is not { } word || !OwnerCommandKindNames.TryParse(word, out var kind))
        {
            return Refused(StatusCodes.Status400BadRequest, NotFromPage);
        }

        if (await queries.FindTaskAsync(new TaskKey(key), ct) is not { Task: var task })
        {
            return Results.NotFound();
        }

        var now = time.GetUtcNow();
        var isOffered = attempt == task.Attempt && CommandOffer.KindsOf(task, now).Contains(kind);
        if (!isOffered || task.Issue is not { } issue)
        {
            return Refused(StatusCodes.Status409Conflict, NotTakenNow);
        }

        var purpose = OutboxPurpose.For(FormPurpose, form);
        if (await WaitsForAnotherFormAsync(commandQueries, task, purpose, now, ct))
        {
            return Refused(StatusCodes.Status409Conflict, NotTakenNow);
        }

        var draft = CommandText.Compose(kind, body.Text ?? "");
        if (draft is CommandDraft.Refused refused)
        {
            return Refused(StatusCodes.Status400BadRequest, refused.Reason);
        }

        var comment = ((CommandDraft.Ready)draft).Comment;
        var payload = new PostCommandPayload(task.Repository, CommandOffer.NumberOf(task, issue), kind, comment);
        var action = new PurposedOutboxAction(OutboxActionType.PostCommand, payload, purpose);

        // The activity of a request is recorded by nobody, and the worker would drop a delivery under it.
        Activity.Current = null;
        var written = await outbox.EnqueueForTaskAsync(task.Key, task.Attempt, task.State, [action], ct);

        if (written is OutboxWriteResult.TaskMovedOn)
        {
            return Refused(StatusCodes.Status409Conflict, NotTakenNow);
        }

        var isStored = written is OutboxWriteResult.Written { Count: 0 };
        if (isStored && await commandQueries.FindCommandTextAsync(task.Key, task.Attempt, purpose, ct) != comment)
        {
            return Refused(StatusCodes.Status409Conflict, FirstTextTaken);
        }

        return Results.NoContent();
    }

    public static async Task<IResult> StopAsync(long key, StopRequestDto body, ITaskQueue queue, CancellationToken ct)
    {
        if (body.Attempt is not { } attempt)
        {
            return Refused(StatusCodes.Status400BadRequest, NotFromPage);
        }

        var stopped = await queue.StopAsync(new TaskKey(key), attempt, ct);

        return stopped switch
        {
            TransitionResult.Applied => Results.NoContent(),
            TransitionResult.Missing => Results.NotFound(),
            TransitionResult.NotApplicable => Refused(StatusCodes.Status409Conflict, NothingToStop),
            _ => throw new InvalidOperationException($"A stop cannot end as {stopped}."),
        };
    }

    private static IResult Refused(int status, string error) => Results.Json(new { error }, statusCode: status);

    private static async Task<bool> WaitsForAnotherFormAsync(
        ICommandQueries commandQueries, TaskRow task, OutboxPurpose purpose, DateTimeOffset now, CancellationToken ct)
    {
        var sent = await commandQueries.LastSentAsync([task.Key], ct);
        if (!CommandOffer.IsOnItsWay(sent.GetValueOrDefault(task.Key), now))
        {
            return false;
        }

        return await commandQueries.FindCommandTextAsync(task.Key, task.Attempt, purpose, ct) is null;
    }
}
