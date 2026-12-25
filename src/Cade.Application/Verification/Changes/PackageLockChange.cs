namespace Cade.Application.Verification.Changes;

public sealed record PackageLockChange(string Name, PackageLockChangeKind Kind, string? OldVersion, string? NewVersion);
