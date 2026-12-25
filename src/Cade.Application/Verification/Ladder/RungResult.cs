namespace Cade.Application.Verification.Ladder;

/// <summary>
/// Summary is one line without '|' or a line break, for the PR body and a task reason.
/// Details is the text a fix run reads, null unless <see cref="RungStatus.Failed"/>.
/// Fired lists "rule (detail)" entries of the integrity rung, empty for the others.
/// </summary>
public sealed record RungResult(string Rung, RungStatus Status, string Summary, string? Details, IReadOnlyList<string> Fired)
{
    private const string NotConfigured = "not configured for this project";

    public static RungResult Passed(string rung, string summary) =>
        new(Rung: rung, Status: RungStatus.Passed, Summary: summary, Details: null, Fired: []);

    public static RungResult Failed(string rung, string text, IReadOnlyList<string> fired) =>
        new(Rung: rung, Status: RungStatus.Failed, Summary: text, Details: text, Fired: fired);

    public static RungResult Skipped(string rung) =>
        new(Rung: rung, Status: RungStatus.Skipped, Summary: NotConfigured, Details: null, Fired: []);
}
