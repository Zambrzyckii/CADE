namespace Cade.Panel.Api.Repositories;

internal sealed record ItemsResponseDto(IReadOnlyList<ItemLineDto> Items, bool Cut);
