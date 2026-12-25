using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed record TurnDto(
    [property: JsonConverter(typeof(ObjectOrAbsentConverter<MessageDto>))] MessageDto? Message);
