using System.Text.Json.Serialization;

namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed record ContentItemDto(
    string? Type,
    string? Name,
    string? Text,
    string? Id,
    [property: JsonConverter(typeof(ObjectOrAbsentConverter<ToolInputDto>))] ToolInputDto? Input,
    string? ToolUseId,
    bool? IsError);
