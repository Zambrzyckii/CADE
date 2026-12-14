using System.Globalization;
using System.Text;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class PostCommentHandler(IRepositoryHost host, IssueTargetResolver targets) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.PostComment;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (PostCommentPayload)action.Payload;
        var held = SecretScanPolicy.NeedlesFor(secrets)
            .FirstOrDefault(needle => payload.Body.Contains(needle.Text, StringComparison.Ordinal));
        if (held is not null)
        {
            throw new OutboxRefusedException($"Comment held back, it contains {held.Label}.");
        }

        var bytes = Encoding.UTF8.GetByteCount(payload.Body);
        if (bytes > CommentText.MaxBytes)
        {
            throw new OutboxRefusedException(
                $"Comment held back, it has {bytes.ToString(CultureInfo.InvariantCulture)} bytes.");
        }

        if (payload.Body.Contains(OutboxMarker.Prefix, StringComparison.Ordinal))
        {
            throw new OutboxRefusedException("Comment held back, it contains a CADE marker.");
        }

        var number = await targets.NumberOfAsync(payload.Repository, payload.Target, secrets, ct);
        var marker = OutboxMarker.ForKey(action.IdempotencyKey);
        var existing = await host.FindCommentAsync(payload.Repository, number, marker, secrets, ct);
        var id = existing
            ?? await host.CreateCommentAsync(payload.Repository, number, $"{payload.Body}\n\n{marker}", secrets, ct);
        return OutboxResult.None with { CommentId = id };
    }
}
