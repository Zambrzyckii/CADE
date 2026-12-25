using System.Text.Json;
using Cade.Adapters.Postgres.Jsonb;
using Cade.Application.Delivery.ExternalReview;

namespace Cade.Adapters.Postgres.Delivery.ExternalReview;

internal static class ReviewTextCodec
{
    public static string Serialize(IReadOnlyList<ReviewText> texts) => JsonSerializer.Serialize(
        texts.Select(text => new ReviewTextDto(
            Source: text.Source, Id: text.Id, AuthorId: text.Author.Id, AuthorLogin: text.Author.Login, At: text.At,
            Body: text.Body)),
        Json.Database);
}
