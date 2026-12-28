namespace Cade.Application.Outbox.Items;

public abstract record ItemWriteResult
{
    public sealed record Written(int Count) : ItemWriteResult;

    public sealed record ItemNotOpen : ItemWriteResult;

    public sealed record ActionWaiting : ItemWriteResult;

    public sealed record OtherPayload : ItemWriteResult;
}
