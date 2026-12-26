using System.Globalization;
using Cade.Domain.Issues;

namespace Cade.Application.Delivery.ExternalReview;

public sealed record ReviewText(string Source, long Id, HostUser Author, DateTimeOffset At, string Body)
{
    public const string CommentSource = "comment";
    public const string ReviewSource = "review";
    public const string ReviewCommentSource = "review_comment";

    public string Signature =>
        string.Create(CultureInfo.InvariantCulture, $"{Author.Login} at {At.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}");
}
