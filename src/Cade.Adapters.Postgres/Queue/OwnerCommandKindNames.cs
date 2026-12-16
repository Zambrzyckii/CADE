using Cade.Application.Intake;

namespace Cade.Adapters.Postgres.Queue;

internal static class OwnerCommandKindNames
{
    public static string ToDb(OwnerCommandKind kind) => kind switch
    {
        OwnerCommandKind.Answer => "answer",
        OwnerCommandKind.Retry => "retry",
        OwnerCommandKind.Fix => "fix",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static OwnerCommandKind Parse(string value)
    {
        foreach (var kind in Enum.GetValues<OwnerCommandKind>())
        {
            if (ToDb(kind) == value)
            {
                return kind;
            }
        }

        throw new InvalidOperationException($"Unknown owner command '{value}' in the database.");
    }
}
