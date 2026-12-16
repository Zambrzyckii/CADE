using Cade.Application.Verification.Changes;
using Cade.Domain.Tasks;

namespace Cade.Application.Policy;

public sealed record RoutineCategory(
    string Name,
    IReadOnlyList<PathGlob> OnlyPaths,
    IReadOnlyList<TaskKind> Kinds,
    IReadOnlyList<string> Labels,
    int? MaxLines);
