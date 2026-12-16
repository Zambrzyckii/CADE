namespace Cade.Application.Verification.Changes;

public sealed record FileChange(
    string Path, string? OldPath, ChangeKind Kind, bool IsBinary, IReadOnlyList<string> AddedLines, IReadOnlyList<string> RemovedLines,
    string Patch);
