namespace Cade.Adapters.Postgres.Delivery.ExternalReview;

internal sealed record ReviewTextDto(
    string Source, long Id, long AuthorId, string AuthorLogin, DateTimeOffset At, string Body);
