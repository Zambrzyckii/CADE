namespace Cade.Domain.Runs;

public static class RunKindNames
{
    private static readonly EnumNames<RunKind> Table = new(new Dictionary<RunKind, string>
    {
        [RunKind.Implement] = "implement",
        [RunKind.Review] = "review",
        [RunKind.Fix] = "fix",
        [RunKind.Plan] = "plan",
        [RunKind.Sweep] = "sweep",
        [RunKind.Triage] = "triage",
    });

    public static string Name(RunKind kind) => Table.Name(kind);

    public static RunKind Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out RunKind kind) => Table.TryParse(name, out kind);
}
