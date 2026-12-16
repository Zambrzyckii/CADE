namespace Cade.Application.Verification.Changes;

public sealed record ChangeSet(IReadOnlyList<FileChange> Files);
