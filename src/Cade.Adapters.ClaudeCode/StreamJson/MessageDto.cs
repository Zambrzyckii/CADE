using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed record MessageDto(
    [property: JsonConverter(typeof(ObjectsOrAbsentConverter<ContentItemDto>))] IReadOnlyList<ContentItemDto>? Content);
