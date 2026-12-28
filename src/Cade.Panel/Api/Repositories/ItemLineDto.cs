using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Domain.Repositories.Items;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Repositories;

internal sealed record ItemLineDto(
    int Number, string Kind, string State, string Title, IReadOnlyList<string> Labels, DateTimeOffset ChangedAt, bool Finding,
    TaskLineDto? Task)
{
    public static ItemLineDto For(CopiedItem item, TaskRow? task) => new(
        Number: item.Id.Number.Value,
        Kind: RepositoryItemKindNames.Name(item.Kind),
        State: RepositoryItemStateNames.Name(item.State),
        Title: item.Title,
        Labels: item.Labels,
        ChangedAt: item.ChangedAt,
        Finding: item.IsFinding,
        Task: task is null ? null : TaskLineDto.For(task));
}
