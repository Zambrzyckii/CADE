namespace Cade.Application.Verification.Changes;

/// <summary>
/// A change has a rename exactly when it is <see cref="ChangeKind.Renamed"/>.
/// Kind and Rename have private init, so no copy made outside the type can break that.
/// </summary>
public sealed record FileChange(
    string Path, ChangeKind Kind, Rename? Rename, bool IsBinary, IReadOnlyList<string> AddedLines,
    IReadOnlyList<string> RemovedLines, string Patch)
{
    public ChangeKind Kind { get; private init; } = Kind;

    public Rename? Rename { get; private init; } = (Rename is not null) == (Kind == ChangeKind.Renamed)
        ? Rename
        : throw new ArgumentException(
            $"A {Kind} change of '{Path}' {(Rename is null ? "needs" : "cannot have")} a rename.", nameof(Rename));
}
