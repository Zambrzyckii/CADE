namespace Cade.Application.Verification;

public enum PackageLockChangeKind
{
    Added,
    Removed,
    VersionChanged,
    SourceChanged,
}

public sealed record PackageLockChange(string Name, PackageLockChangeKind Kind, string? OldVersion, string? NewVersion);
