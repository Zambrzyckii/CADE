using System.Text;
using Cade.Application.Ports;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using LibGit2Sharp;
using ChangeKind = Cade.Application.Verification.Changes.ChangeKind;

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

    public static CommitId MergeBase(OwnedGitDirectory owned, AgentBranch branch, BranchName baseBranch)
    {
        var repo = owned.Repository;
        var tip = repo.Branches[branch.Value]?.Tip
            ?? throw new StateChangedException($"Branch '{branch.Value}' is missing from the git directory.");
        var baseTip = repo.Branches[baseBranch.Value]?.Tip
            ?? throw new StateChangedException($"Branch '{baseBranch.Value}' is missing from the git directory.");
        var found = repo.ObjectDatabase.FindMergeBase(tip, baseTip)
            ?? throw new StateChangedException($"The branch {branch.Value} has no merge base with {baseBranch.Value}.");
        return CommitId.Parse(found.Sha);
    }

    public static bool IsAncestor(OwnedGitDirectory owned, CommitId ancestor, CommitId descendant)
    {
        var older = CommitDiff.Lookup(owned, ancestor, "Ancestor commit");
        var newer = CommitDiff.Lookup(owned, descendant, "Descendant commit");
        return owned.Repository.ObjectDatabase.FindMergeBase(older, newer)?.Sha == older.Sha;
    }

    public static FileAtCommit ReadFile(OwnedGitDirectory owned, CommitId commitId, string path)
    {
        var commit = CommitDiff.Lookup(owned, commitId);
        var entry = commit.Tree[path];
        if (entry is null)
        {
            return BlockedOnTheWay(commit.Tree, path) ? new FileAtCommit.NotRegular() : new FileAtCommit.Missing();
        }

        if (entry is not { Mode: Mode.NonExecutableFile or Mode.ExecutableFile, Target: Blob blob })
        {
            return new FileAtCommit.NotRegular();
        }

        if (blob.IsBinary)
        {
            return new FileAtCommit.Binary();
        }

        using var stream = blob.GetContentStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return new FileAtCommit.Text(reader.ReadToEnd());
    }

    private static FileChange ToFileChange(PatchEntryChanges entry)
    {
        var kind = KindOf(entry.Status);
        var rename = kind == ChangeKind.Renamed ? new Rename(entry.OldPath) : null;
        if (entry.IsBinaryComparison)
        {
            return new FileChange(
                Path: entry.Path, Kind: kind, Rename: rename, IsBinary: true, AddedLines: [], RemovedLines: [],
                Patch: entry.Patch);
        }

        var (added, removed) = ChangedLines(entry.Patch);
        return new FileChange(
            Path: entry.Path, Kind: kind, Rename: rename, IsBinary: false, AddedLines: added, RemovedLines: removed,
            Patch: entry.Patch);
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

    /// <summary>
    /// A tree gives null for a path where nothing sits and also where a file, a link or a submodule replaces one of its folders.
    /// An absent folder ends the walk with false, because nothing below it can exist.
    /// </summary>
    private static bool BlockedOnTheWay(Tree tree, string path)
    {
        var current = tree;
        foreach (var folder in path.Split('/')[..^1])
        {
            switch (current[folder])
            {
                case null:
                    return false;
                case { Target: Tree inner }:
                    current = inner;
                    break;
                default:
                    return true;
            }
        }

        return false;
    }
}
