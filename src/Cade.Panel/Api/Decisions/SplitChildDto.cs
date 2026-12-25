using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api.Decisions;

internal sealed record SplitChildDto(string Title, string Kind, IReadOnlyList<int> DependsOn)
{
    public static SplitChildDto For(SplitChild child) => new(
        Title: child.Body.Title.Value,
        Kind: TaskKindNames.Name(child.Body.Kind),
        DependsOn: child.DependsOn);
}
