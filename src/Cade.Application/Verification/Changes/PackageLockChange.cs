namespace Cade.Application.Verification.Changes;

public enum PackageLockChangeKind
{
    Added,
    Removed,
    VersionChanged,
    SourceChanged,
}

public sealed record PackageLockChange(string Name, PackageLockChangeKind Kind, string? OldVersion, string? NewVersion);
