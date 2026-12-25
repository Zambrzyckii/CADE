namespace Cade.Adapters.Local.PackageLocks;

internal sealed record PackageLockEntry(string? Version, string? Resolved, string? Integrity);
