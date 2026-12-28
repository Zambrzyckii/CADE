using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support.RepositoryHost;

public sealed class FakeItemHost(FakeRepositoryHost host) : IItemHost
{
    private readonly Dictionary<RepositoryItemId, RepositoryItemSnapshot> _items = [];
    private readonly Dictionary<RepositoryId, IReadOnlyList<string>> _labels = [];
    private readonly Dictionary<CommitId, CommitChecksStatus> _checks = [];
    private readonly Dictionary<CommitId, string> _checkFailures = [];
    private readonly Dictionary<string, int> _calls = [];
    private readonly Dictionary<(string Member, string? Repository), string> _memberFailures = [];
    private string? _mergeRefusal;

    public DateTimeOffset? LastChangedSince { get; private set; }

    public void Add(RepositoryId repository, RepositoryItemSnapshot item)
    {
        var issue = new IssueSnapshot(
            Number: item.Number.Value, Title: item.Title, Body: item.Body,
            State: item.State == RepositoryItemState.Open ? IssueState.Open : IssueState.Closed, Author: item.Author,
            Labels: item.Labels, IsPullRequest: item.Kind == RepositoryItemKind.PullRequest);

        host.AddIssue(issue);
        _items[new RepositoryItemId(repository, item.Number)] = item;
    }

    public void SetChecks(CommitId commit, CommitChecksStatus status) => _checks[commit] = status;

    public void FailChecks(CommitId commit, string message) => _checkFailures[commit] = message;

    public void SetLabels(RepositoryId repository, params string[] names) => _labels[repository] = names;

    public void FailMerge(string message) => _mergeRefusal = message;

    public void Fail(string member, RepositoryId? repository, string message) =>
        _memberFailures[(member, repository?.ToString())] = message;

    public int Calls(string member) => _calls.GetValueOrDefault(member);

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenItemsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(ListOpenItemsAsync), repository, () => WithoutDetail(ItemsOf(repository).Where(IsOpen)));

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListChangedItemsAsync(
        RepositoryId repository, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        LastChangedSince = since;
        var changed = () => WithoutDetail(ItemsOf(repository).Where(item => item.ChangedAt >= since));
        return Enter(nameof(ListChangedItemsAsync), repository, changed);
    }

    public Task<IReadOnlyList<RepositoryItemSnapshot>> ListOpenPullRequestsAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct)
    {
        var pullRequests = ItemsOf(repository).Where(item => item.Kind == RepositoryItemKind.PullRequest).Where(IsOpen);
        return Enter<IReadOnlyList<RepositoryItemSnapshot>>(
            nameof(ListOpenPullRequestsAsync), repository, () => [.. pullRequests]);
    }

    public Task<RepositoryItemSnapshot?> FindItemAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(FindItemAsync), item.Repository, () => _items.TryGetValue(item, out var added) ? Current(added) : null);

    public Task<CommitChecksStatus> ChecksOfAsync(
        RepositoryId repository, CommitId commit, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(ChecksOfAsync), repository, () => StatusOf(commit));

    public Task<IReadOnlyList<string>> ListLabelsAsync(RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(ListLabelsAsync), repository, () => _labels.GetValueOrDefault(repository) ?? []);

    public Task MergePullRequestAsync(RepositoryItemId item, CommitId head, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(MergePullRequestAsync), item.Repository, () => Merge(item, head));

    public Task ClosePullRequestAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(ClosePullRequestAsync), item.Repository, () => Close(item));

    public Task AddOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(AddOwnerLabelsAsync), item.Repository, () => AddLabels(item, labels.Select(label => label.Value)));

    public Task RemoveOwnerLabelsAsync(
        RepositoryItemId item, IReadOnlyList<OwnerLabel> labels, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(RemoveOwnerLabelsAsync), item.Repository, () => RemoveLabels(item, labels.Select(label => label.Value)));

    public Task AddStartLabelAsync(RepositoryItemId item, SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(AddStartLabelAsync), item.Repository, () => AddLabels(item, [AgentLabels.Start]));

    private static bool IsOpen(RepositoryItemSnapshot item) => item.State == RepositoryItemState.Open;

    private static IReadOnlyList<RepositoryItemSnapshot> WithoutDetail(IEnumerable<RepositoryItemSnapshot> items) =>
        [.. items.Select(item => item with { PullRequest = null })];

    private IEnumerable<RepositoryItemSnapshot> ItemsOf(RepositoryId repository) =>
        _items.Where(entry => entry.Key.Repository == repository)
            .Select(entry => Current(entry.Value))
            .OrderBy(item => item.Number.Value);

    private RepositoryItemSnapshot Current(RepositoryItemSnapshot added)
    {
        var issue = host.IssueOf(added.Number.Value);
        var openOrClosed = issue.State == IssueState.Open ? RepositoryItemState.Open : RepositoryItemState.Closed;
        var state = added.State == RepositoryItemState.Merged ? added.State : openOrClosed;

        return added with { State = state, Labels = issue.Labels };
    }

    private int Merge(RepositoryItemId item, CommitId head)
    {
        if (_mergeRefusal is { } refusal)
        {
            _mergeRefusal = null;
            throw new StateChangedException(refusal);
        }

        var number = item.Number.Value;
        _items[item] = _items[item] with { State = RepositoryItemState.Merged };
        host.SetIssueState(number, IssueState.Closed);
        host.SetState(number, new PullRequestSnapshot(PullRequestState.Merged, head, DateTimeOffset.UtcNow));
        return 0;
    }

    private int Close(RepositoryItemId item)
    {
        var number = item.Number.Value;
        host.SetIssueState(number, IssueState.Closed);
        if (_items[item].PullRequest is { } detail)
        {
            host.SetState(number, new PullRequestSnapshot(PullRequestState.Closed, detail.Head, DateTimeOffset.UtcNow));
        }

        return 0;
    }

    private int AddLabels(RepositoryItemId item, IEnumerable<string> names)
    {
        var issue = host.IssueOf(item.Number.Value);
        host.AddIssue(issue with { Labels = [.. issue.Labels.Union(names, StringComparer.OrdinalIgnoreCase)] });
        return 0;
    }

    private int RemoveLabels(RepositoryItemId item, IEnumerable<string> names)
    {
        var issue = host.IssueOf(item.Number.Value);
        host.AddIssue(issue with { Labels = [.. issue.Labels.Except(names, StringComparer.OrdinalIgnoreCase)] });
        return 0;
    }

    private CommitChecksStatus StatusOf(CommitId commit) =>
        _checkFailures.TryGetValue(commit, out var failure)
            ? throw new UnavailableException(failure)
            : _checks.GetValueOrDefault(commit, CommitChecksStatus.None);

    private Task<T> Enter<T>(string member, RepositoryId repository, Func<T> action)
    {
        _calls[member] = _calls.GetValueOrDefault(member) + 1;
        var failure = _memberFailures.GetValueOrDefault((member, repository.ToString()))
            ?? _memberFailures.GetValueOrDefault((member, null));

        return failure is null ? Task.FromResult(action()) : Task.FromException<T>(new InvalidOperationException(failure));
    }
}
