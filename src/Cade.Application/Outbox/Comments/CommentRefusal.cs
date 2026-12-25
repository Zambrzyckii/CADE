using Cade.Application.Delivery;

namespace Cade.Application.Outbox.Comments;

public sealed record CommentRefusal(string Reason, SecretNeedle? Secret)
{
    public string Message => $"Comment refused, {Reason}.";
}
