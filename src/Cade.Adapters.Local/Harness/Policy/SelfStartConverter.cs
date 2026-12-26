using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cade.Adapters.Local.Harness.Policy;

/// <summary>
/// The serializer checks no member of a type that has its own converter.
/// This one therefore refuses an unknown, a missing and a repeated member itself.
/// </summary>
internal sealed class SelfStartConverter : JsonConverter<SelfStartDocument>
{
    public override SelfStartDocument Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("open"))
        {
            return new SelfStartDocument.Open();
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw Refused();
        }

        int? pullRequests = null;
        int? percent = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (pullRequests is null && reader.ValueTextEquals("minimumPullRequests"))
            {
                pullRequests = ReadInteger(ref reader);
            }
            else if (percent is null && reader.ValueTextEquals("minimumMergedAsIsPercent"))
            {
                percent = ReadInteger(ref reader);
            }
            else
            {
                throw Refused();
            }
        }

        return pullRequests is { } minimumPullRequests && percent is { } minimumPercent
            ? new SelfStartDocument.Thresholds(
                MinimumPullRequests: minimumPullRequests, MinimumMergedAsIsPercent: minimumPercent)
            : throw Refused();
    }

    public override void Write(Utf8JsonWriter writer, SelfStartDocument value, JsonSerializerOptions options) =>
        throw new NotSupportedException();

    private static int ReadInteger(ref Utf8JsonReader reader) =>
        reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value)
            ? value
            : throw Refused();

    private static JsonException Refused() => new(
        "selfStart must be 'open' or an object that holds the integers minimumPullRequests and minimumMergedAsIsPercent, "
        + "each once, and nothing else");
}
