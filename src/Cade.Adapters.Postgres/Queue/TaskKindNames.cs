using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Queue;

internal static class TaskKindNames
{
    public static string ToDb(TaskKind kind) => kind switch
    {
        TaskKind.Spec => "spec",
        TaskKind.Feature => "feature",
        TaskKind.Fix => "fix",
        TaskKind.Chore => "chore",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static TaskKind Parse(string value)
    {
        foreach (var kind in Enum.GetValues<TaskKind>())
        {
            if (ToDb(kind) == value)
            {
                return kind;
            }
        }

        throw new InvalidOperationException($"Unknown task kind '{value}' in the database.");
    }
}
