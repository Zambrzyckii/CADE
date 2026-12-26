using Cade.Domain;

namespace Cade.Application.Intake.Commands;

public static class OwnerCommandKindNames
{
    private static readonly EnumNames<OwnerCommandKind> Table = new(new Dictionary<OwnerCommandKind, string>
    {
        [OwnerCommandKind.Answer] = "answer",
        [OwnerCommandKind.Retry] = "retry",
        [OwnerCommandKind.Fix] = "fix",
        [OwnerCommandKind.Approve] = "approve",
        [OwnerCommandKind.Reject] = "reject",
    });

    public static string Name(OwnerCommandKind kind) => Table.Name(kind);

    public static OwnerCommandKind Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out OwnerCommandKind kind) => Table.TryParse(name, out kind);
}
