using Cade.Application.Outbox;

namespace Cade.Panel.Api.ItemActions;

internal abstract record ItemActionDraft
{
    public sealed record Ready(OutboxActionType Type, object Payload) : ItemActionDraft;

    public sealed record Refused(int Status, string Error) : ItemActionDraft;
}
