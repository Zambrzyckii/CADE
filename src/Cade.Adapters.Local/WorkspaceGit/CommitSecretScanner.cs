using System.Text;
using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class CommitSecretScanner
{
    private static readonly CompareOptions RenameDetection = new() { Similarity = SimilarityOptions.Renames };

    public static SecretNeedle? Find(
        OwnedGitDirectory owned, Workspace workspace, CommitId commitId, IReadOnlyList<SecretNeedle> needles)
    {
        var repo = owned.Repository;
        var baseCommit = repo.Lookup<Commit>(workspace.BaseCommit.Value)
            ?? throw new InvalidOperationException($"Base commit '{workspace.BaseCommit.Value}' is missing from the git directory.");
        var commit = repo.Lookup<Commit>(commitId.Value)
            ?? throw new InvalidOperationException($"Commit '{commitId.Value}' is missing from the git directory.");

        var encoded = needles.Select(needle => (Needle: needle, Bytes: Encoding.UTF8.GetBytes(needle.Text))).ToArray();

        foreach (var change in repo.Diff.Compare<TreeChanges>(baseCommit.Tree, commit.Tree, RenameDetection))
        {
            if (change.Status == ChangeKind.Deleted)
            {
                continue;
            }

            var inPath = Match(encoded, Encoding.UTF8.GetBytes(change.Path))
                ?? (change.Status == ChangeKind.Renamed ? Match(encoded, Encoding.UTF8.GetBytes(change.OldPath)) : null);
            if (inPath is not null)
            {
                return inPath;
            }

            if (commit.Tree[change.Path]?.Target is not Blob blob)
            {
                continue;
            }

            if (Match(encoded, Read(blob)) is { } inContent)
            {
                return inContent;
            }
        }

        return null;
    }

    private static SecretNeedle? Match((SecretNeedle Needle, byte[] Bytes)[] needles, byte[] haystack)
    {
        foreach (var (needle, bytes) in needles)
        {
            if (bytes.Length > 0 && haystack.AsSpan().IndexOf(bytes) >= 0)
            {
                return needle;
            }
        }

        return null;
    }

    private static byte[] Read(Blob blob)
    {
        using var stream = blob.GetContentStream();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
