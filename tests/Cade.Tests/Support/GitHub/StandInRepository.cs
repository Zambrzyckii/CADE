using System.Globalization;
using System.Text.RegularExpressions;
using LibGit2Sharp;

namespace Cade.Tests.Support.GitHub;

// Every item was written by Owner, who the token of the worker belongs to.
public sealed partial class StandInRepository(TempRepo remote)
{
    public const string FullName = "test/sample";
    public const long Owner = 42;

    private readonly Lock _gate = new();
    private readonly SortedDictionary<int, StandInItem> _items = [];
    private long _lastCommentId = 1000;

    public IReadOnlyList<StandInItem> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items.Values];
            }
        }
    }

    public StandInItem Item(int number) =>
        Find(number) ?? throw new InvalidOperationException($"The stand-in for GitHub has no item {number}.");

    public StandInItem? Find(int number)
    {
        lock (_gate)
        {
            return _items.GetValueOrDefault(number);
        }
    }

    public int OpenIssue(string title, string body, params string[] labels) =>
        Add(number => new StandInItem(number, title, body, DateTimeOffset.UtcNow) { Labels = [.. labels] });

    public int OpenPullRequest(string title, string body, StandInBranches branches) =>
        Add(number => new StandInItem(number, title, body, DateTimeOffset.UtcNow) { Branches = branches });

    public StandInComment Comment(int number, string text, long author = Owner)
    {
        lock (_gate)
        {
            var comment = new StandInComment(++_lastCommentId, author, text, DateTimeOffset.UtcNow);
            Change(number, item => item with { Comments = item.Comments.Add(comment) });
            return comment;
        }
    }

    public void AddLabel(int number, string label) =>
        Change(number, item => item.Labels.Contains(label) ? item : item with { Labels = item.Labels.Add(label) });

    public bool RemoveLabel(int number, string label)
    {
        lock (_gate)
        {
            var carried = Item(number).Labels.Contains(label);
            Change(number, item => item with { Labels = item.Labels.Remove(label) });
            return carried;
        }
    }

    public void WriteBody(int number, string body) => Change(number, item => item with { Body = body });

    public void Close(int number) => Change(number, item => item with { ClosedAt = item.ClosedAt ?? DateTimeOffset.UtcNow });

    public string HeadCommit(StandInItem pullRequest) => remote.BranchTip(BranchesOf(pullRequest).Head);

    // Closes the issues that the body names, as GitHub does.
    public void Merge(int number)
    {
        lock (_gate)
        {
            var pullRequest = Item(number);
            MergeBranches(BranchesOf(pullRequest), pullRequest.Title);
            var now = DateTimeOffset.UtcNow;
            Change(number, item => item with { MergedAt = now, ClosedAt = now });
            foreach (Match match in ClosingWord().Matches(pullRequest.Body))
            {
                Close(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }
    }

    private static StandInBranches BranchesOf(StandInItem item) =>
        item.Branches ?? throw new InvalidOperationException($"Item {item.Number} is no pull request.");

    [GeneratedRegex(@"\bCloses #(\d+)")]
    private static partial Regex ClosingWord();

    private int Add(Func<int, StandInItem> create)
    {
        lock (_gate)
        {
            var number = _items.Count + 1;
            _items[number] = create(number);
            return number;
        }
    }

    private void Change(int number, Func<StandInItem, StandInItem> change)
    {
        lock (_gate)
        {
            _items[number] = change(Item(number));
        }
    }

    private void MergeBranches(StandInBranches branches, string title)
    {
        using var repository = new Repository(remote.Path);
        var target = repository.Branches[branches.Base].Tip;
        var head = repository.Branches[branches.Head].Tip;
        var merged = repository.ObjectDatabase.MergeCommits(target, head, new MergeTreeOptions());
        if (merged.Status != MergeTreeStatus.Succeeded)
        {
            throw new InvalidOperationException($"{branches.Head} does not merge into {branches.Base}.");
        }

        var author = new Signature("Owner", "owner@example.invalid", DateTimeOffset.UtcNow);
        var commit = repository.ObjectDatabase.CreateCommit(author, author, $"Merge {title}", merged.Tree, [target, head], false);
        repository.Refs.UpdateTarget(repository.Refs[$"refs/heads/{branches.Base}"], commit.Id);
    }
}
