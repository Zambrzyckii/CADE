using Cade.Application.Verification.Changes;

namespace Cade.Application.Ports.Repositories;

public interface IPackageLockReader
{
    // Never throws for a text, because the agent wrote it. A null side stands for no file.
    PackageLockSummary Compare(string? before, string? after);
}
