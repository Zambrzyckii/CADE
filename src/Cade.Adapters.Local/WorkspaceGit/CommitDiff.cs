using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class CommitDiff
{
    private static readonly CompareOptions RenameDetection = new() { Similarity = SimilarityOptions.Renames };

    public static Commit Lookup(OwnedGitDirectory owned, CommitId id, string label = "Commit") =>
        owned.Repository.Lookup<Commit>(id.Value)
            ?? throw new InvalidOperationException($"{label} '{id.Value}' is missing from the git directory.");

    public static T Compare<T>(OwnedGitDirectory owned, Commit from, Commit to)
        where T : class, IDiffResult =>
        owned.Repository.Diff.Compare<T>(from.Tree, to.Tree, RenameDetection);
}
