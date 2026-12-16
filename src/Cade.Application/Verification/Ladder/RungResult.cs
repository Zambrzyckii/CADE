namespace Cade.Application.Verification.Ladder;

// Summary is one line without '|' or a line break, for the PR body and a task reason. Details is the text a fix run
// reads, null unless Failed. Fired lists "rule (detail)" entries of the integrity rung, empty for the others.
public sealed record RungResult(string Rung, RungStatus Status, string Summary, string? Details, IReadOnlyList<string> Fired);
