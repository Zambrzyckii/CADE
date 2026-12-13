namespace Cade.Application.Verification;

public sealed record ChangeSet(IReadOnlyList<FileChange> Files);
