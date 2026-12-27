using System.Diagnostics;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api.Commands;

internal static class CommandEndpoints
{
    private const string NotFromPage = "This request did not come from a page of the panel.";
    private const string NotTakenNow = "The task does not take this command now.";
    private const string FormPurpose = "form";

    public static async Task<IResult> SendAsync(
        long key, SendCommandDto body, IPanelQueries queries, IOutboxStore outbox, TimeProvider time, CancellationToken ct)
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

        var isOffered = attempt == task.Attempt && CommandOffer.KindsOf(task, time.GetUtcNow()).Contains(kind);
        if (!isOffered || task.Issue is not { } issue)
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
        var action = new PurposedOutboxAction(OutboxActionType.PostCommand, payload, OutboxPurpose.For(FormPurpose, form));

        // The activity of a request is recorded by nobody, and the worker would drop a delivery under it.
        Activity.Current = null;
        var written = await outbox.EnqueueForTaskAsync(task.Key, task.Attempt, task.State, [action], ct);

        return written is OutboxWriteResult.TaskMovedOn
            ? Refused(StatusCodes.Status409Conflict, NotTakenNow)
            : Results.NoContent();
    }

    private static IResult Refused(int status, string error) => Results.Json(new { error }, statusCode: status);
}
