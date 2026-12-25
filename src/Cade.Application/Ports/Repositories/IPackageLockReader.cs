using Cade.Application.Verification.Changes;

namespace Cade.Application.Ports.Repositories;

public interface IPackageLockReader
{
    /// <summary>Never throws for a text, because the agent wrote it. A null side stands for no file.</summary>
    PackageLockSummary Compare(string? before, string? after);
}
