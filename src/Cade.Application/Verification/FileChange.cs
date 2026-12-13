namespace Cade.Application.Verification;

public sealed record FileChange(
    string Path, string? OldPath, ChangeKind Kind, bool Binary, IReadOnlyList<string> AddedLines, IReadOnlyList<string> RemovedLines,
    string Patch);
