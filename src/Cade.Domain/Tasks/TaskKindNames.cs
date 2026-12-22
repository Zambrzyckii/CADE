namespace Cade.Domain.Tasks;

public static class TaskKindNames
{
    private static readonly EnumNames<TaskKind> Table = new(new Dictionary<TaskKind, string>
    {
        [TaskKind.Spec] = "spec",
        [TaskKind.Feature] = "feature",
        [TaskKind.Fix] = "fix",
        [TaskKind.Chore] = "chore",
        [TaskKind.Epic] = "epic",
    });

    public static string Name(TaskKind kind) => Table.Name(kind);

    public static TaskKind Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out TaskKind kind) => Table.TryParse(name, out kind);
}
