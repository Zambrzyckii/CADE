using Cade.Domain.Runs;

namespace Cade.Adapters.Postgres.Runs;

internal static class RunKindNames
{
    public static string ToDb(RunKind kind) => kind switch
    {
        RunKind.Implement => "implement",
        RunKind.Review => "review",
        RunKind.Fix => "fix",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
