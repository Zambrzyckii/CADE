using Cade.Application.Verification.Changes;

namespace Cade.Application.Ports;

public interface IPackageLockReader
{
    /// <summary>
    /// The packages that differ between two texts of an npm package-lock.json, where a null side stands for no file.
    /// Never throws for a text, because the agent wrote it.
    /// A text that is no lock file of lockfileVersion 2 or 3 gives PackageLockSummary.Unreadable with a problem of one line.
    /// </summary>
    PackageLockSummary Compare(string? before, string? after);
}
