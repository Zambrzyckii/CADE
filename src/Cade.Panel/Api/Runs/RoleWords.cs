using Cade.Domain.Runs;

namespace Cade.Panel.Api.Runs;

internal static class RoleWords
{
    public const string ReviewerRole = "reviewer";
    public const string PlannerRole = "planner";
    public const string TriageRole = "triage";

    public const string CadeAuthor = "cade";
    public const string AgentAuthor = "agent";

    private const string WriterRole = "writer";
    private const string SweepRole = "sweep";
    internal const string ChecksRole = "checks";

    public static string RoleOf(RunKind kind) => kind switch
    {
        RunKind.Implement or RunKind.Fix => WriterRole,
        RunKind.Review => ReviewerRole,
        RunKind.Plan => PlannerRole,
        RunKind.Sweep => SweepRole,
        RunKind.Triage => TriageRole,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
    };
}
