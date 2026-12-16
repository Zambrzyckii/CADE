using Cade.Application.Verification.Changes;

namespace Cade.Application.Ports;

public interface IPackageLockReader
{
    // The packages that differ between two texts of an npm package-lock.json, or of nothing when a side is null. The texts are
    // agent written, so a text that is not a readable lock file of lockfileVersion 2 or 3 gives an InvalidInputException whose
    // message is one line. No other exception leaves it for such a text.
    IReadOnlyList<PackageLockChange> Compare(string? before, string? after);
}
