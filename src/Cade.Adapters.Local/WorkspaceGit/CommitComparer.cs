using System.Text;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using LibGit2Sharp;
using ChangeKind = Cade.Application.Verification.ChangeKind;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class CommitComparer
{
    private const string HunkStart = "@@";

    public static ChangeSet Compare(OwnedGitDirectory owned, CommitId from, CommitId to)
    {
        var fromCommit = CommitDiff.Lookup(owned, from, "From commit");
        var toCommit = CommitDiff.Lookup(owned, to, "To commit");

        using var patch = CommitDiff.Compare<Patch>(owned, fromCommit, toCommit);
        var files = patch
            .Select(ToFileChange)
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();
        return new ChangeSet(files);
    }

    public static string? ReadFile(OwnedGitDirectory owned, CommitId commitId, string path)
    {
        var commit = CommitDiff.Lookup(owned, commitId);
        var entry = commit.Tree[path];
        if (entry is not { Mode: Mode.NonExecutableFile or Mode.ExecutableFile, Target: Blob blob })
        {
            return null;
        }

        if (blob.IsBinary)
        {
            throw new InvalidInputException($"File '{path}' at commit '{commitId.Value}' is binary.");
        }

        using var stream = blob.GetContentStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static FileChange ToFileChange(PatchEntryChanges entry)
    {
        var kind = KindOf(entry.Status);
        var oldPath = kind == ChangeKind.Renamed ? entry.OldPath : null;
        if (entry.IsBinaryComparison)
        {
            return new FileChange(entry.Path, oldPath, kind, true, [], [], entry.Patch);
        }

        var (added, removed) = ChangedLines(entry.Patch);
        return new FileChange(entry.Path, oldPath, kind, false, added, removed, entry.Patch);
    }

    private static ChangeKind KindOf(LibGit2Sharp.ChangeKind status) => status switch
    {
        LibGit2Sharp.ChangeKind.Added or LibGit2Sharp.ChangeKind.Copied => ChangeKind.Added,
        LibGit2Sharp.ChangeKind.Deleted => ChangeKind.Deleted,
        LibGit2Sharp.ChangeKind.Renamed => ChangeKind.Renamed,
        LibGit2Sharp.ChangeKind.Modified or LibGit2Sharp.ChangeKind.TypeChanged => ChangeKind.Modified,
        _ => throw new InvalidOperationException($"Change kind '{status}' is not expected between two commits."),
    };

    private static (List<string> Added, List<string> Removed) ChangedLines(string patch)
    {
        var added = new List<string>();
        var removed = new List<string>();
        var inHunk = false;
        foreach (var raw in patch.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith(HunkStart, StringComparison.Ordinal))
            {
                inHunk = true;
            }
            else if (inHunk && line.StartsWith('+'))
            {
                added.Add(line[1..]);
            }
            else if (inHunk && line.StartsWith('-'))
            {
                removed.Add(line[1..]);
            }
        }

        return (added, removed);
    }
}
