using Cade.Adapters.GitHub;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support;

public sealed class FakeRepositoryHost(string remotePath) : IRepositoryHost
{
    private static readonly CommitId OpenHead = CommitId.Parse("0123456789abcdef0123456789abcdef01234567");

    private readonly List<PullRequestDraft> _created = [];
    private readonly List<string> _createTokens = [];
    private readonly List<ExistingPullRequest> _updated = [];
    private readonly Dictionary<(string Head, string Base), ExistingPullRequest> _open = [];
    private readonly Dictionary<int, PullRequestSnapshot> _states = [];
    private readonly Dictionary<int, string> _failures = [];
    private readonly Dictionary<int, string> _issueReadFailures = [];
    private readonly Dictionary<int, IssueSnapshot> _issues = [];
    private readonly Dictionary<int, List<string>> _labels = [];
    private readonly Dictionary<int, List<IssueCommentSnapshot>> _comments = [];
    private readonly Dictionary<int, List<ReviewSnapshot>> _reviews = [];
    private readonly Dictionary<int, List<ReviewCommentSnapshot>> _reviewComments = [];
    private readonly Dictionary<int, List<string>> _posted = [];
    private readonly List<IssueSnapshot> _createdIssues = [];
    private readonly List<IssueNumber> _closedIssues = [];
    private readonly Dictionary<string, int> _calls = [];
    private readonly Dictionary<(string Member, string? Repository), string> _memberFailures = [];
    private int _nextNumber = 1;
    private long _nextCommentId = 1;

    public IReadOnlyList<PullRequestDraft> Created => _created;

    public IReadOnlyList<string> CreateTokens => _createTokens;

    public IReadOnlyList<ExistingPullRequest> Updated => _updated;

    public IReadOnlyList<IssueSnapshot> CreatedIssues => _createdIssues;

    public IReadOnlyList<IssueNumber> ClosedIssues => _closedIssues;

    public HostUser TokenUser { get; set; } = new(1, "owner");

    public bool IgnoreCreatorFilter { get; set; }

    public DateTimeOffset? LastCommentsSince { get; private set; }

    public Func<Task>? BeforeListComments { get; set; }

    /// <summary>
    /// Stands for a pull request that an earlier delivery created, so publishing a draft for the same head and base updates it.
    /// Later numbers continue after its number.
    /// </summary>
    public void AddOpenPullRequest(int number, AgentBranch head, BranchName baseBranch, string body = "")
    {
        _open[(head.Value, baseBranch.Value)] = new ExistingPullRequest(
            new PullRequestRef(number, new Uri($"https://example.invalid/pr/{number}")), body);
        _nextNumber = Math.Max(_nextNumber, number + 1);
    }

    public void SetState(int number, PullRequestSnapshot state) => _states[number] = state;

    public void FailStateReadFor(int number, string message) => _failures[number] = message;

    public void FailIssueRead(int number, string message) => _issueReadFailures[number] = message;

    /// <summary>
    /// Makes the member of this class with that name throw InvalidOperationException for the repository.
    /// <see cref="IdentityAsync"/> has no repository, so it takes null.
    /// </summary>
    public void Fail(string member, RepositoryId? repository, string message) =>
        _memberFailures[(member, repository?.ToString())] = message;

    public int Calls(string member) => _calls.GetValueOrDefault(member);

    public void AddIssue(IssueSnapshot issue)
    {
        _issues[issue.Number] = issue;
        _labels[issue.Number] = [.. issue.Labels];
        _nextNumber = Math.Max(_nextNumber, issue.Number + 1);
    }

    public void SetIssueState(int number, IssueState state) => _issues[number] = _issues[number] with { State = state };

    public void AddComment(int number, IssueCommentSnapshot comment)
    {
        CommentsOf(number).Add(comment);
        _nextCommentId = Math.Max(_nextCommentId, comment.Id + 1);
    }

    public void AddReview(int number, ReviewSnapshot review) =>
        _reviews[number] = [.. _reviews.GetValueOrDefault(number) ?? [], review];

    public void AddReviewComment(int number, ReviewCommentSnapshot comment) =>
        _reviewComments[number] = [.. _reviewComments.GetValueOrDefault(number) ?? [], comment];

    public IReadOnlyList<string> Comments(int number) => _posted.GetValueOrDefault(number) ?? [];

    public IReadOnlyList<string> LabelsOf(int number) => _labels.GetValueOrDefault(number) ?? [];

    public RemoteUrl CloneUrl(RepositoryId repository) => RemoteUrl.Parse(remotePath);

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) => new(CloneUrl(repository), null);

    public string? BodyOf(AgentBranch head) =>
        _open.FirstOrDefault(entry => entry.Key.Head == head.Value).Value?.Body;

    public Task<ExistingPullRequest?> FindOpenPullRequestAsync(
        RepositoryId repository, AgentBranch head, BranchName? baseBranch, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(FindOpenPullRequestAsync),
            repository,
            () => _open
                .Where(entry => entry.Key.Head == head.Value && (baseBranch is null || entry.Key.Base == baseBranch.Value))
                .Select(entry => entry.Value)
                .FirstOrDefault(found => _states.GetValueOrDefault(found.Ref.Number)?.State is null or PullRequestState.Open));

    public Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        _created.Add(draft);
        _createTokens.Add(secrets.Get(GitHubSecretKeys.Token).Value);
        var number = _nextNumber++;
        var reference = new PullRequestRef(number, new Uri($"https://example.invalid/pr/{number}"));
        _open[(draft.Head.Value, draft.Base.Value)] = new ExistingPullRequest(reference, draft.Body);
        return Task.FromResult(reference);
    }

    public Task UpdatePullRequestBodyAsync(
        RepositoryId repository, PullRequestNumber number, string body, SecretSet secrets, CancellationToken ct)
    {
        var key = _open.Where(entry => entry.Value.Ref.Number == number.Value).Select(entry => entry.Key).FirstOrDefault();
        if (key != default)
        {
            _open[key] = _open[key] with { Body = body };
        }

        _updated.Add(new ExistingPullRequest(
            new PullRequestRef(number.Value, new Uri($"https://example.invalid/pr/{number.Value}")), body));
        return Task.CompletedTask;
    }

    public Task<PullRequestSnapshot> PullRequestSnapshotAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct)
    {
        if (_failures.TryGetValue(number.Value, out var message))
        {
            return Task.FromException<PullRequestSnapshot>(new InvalidOperationException(message));
        }

        return Task.FromResult(
            _states.GetValueOrDefault(number.Value) ?? new PullRequestSnapshot(PullRequestState.Open, OpenHead, null));
    }

    public Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct) =>
        Enter(nameof(IdentityAsync), null, () => TokenUser);

    public Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, string label, HostUser creator, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(ListOpenIssuesAsync),
            repository,
            () => (IReadOnlyList<IssueSnapshot>)_issues.Values
                .Where(issue => issue.State == IssueState.Open)
                .Where(issue => LabelsOf(issue.Number).Contains(label))
                .Where(issue =>
                    IgnoreCreatorFilter || string.Equals(issue.Author.Login, creator.Login, StringComparison.OrdinalIgnoreCase))
                .OrderBy(issue => issue.Number)
                .Select(WithLabels)
                .ToList());

    public Task<IReadOnlyList<IssueSnapshot>> ListOpenIssuesAsync(
        RepositoryId repository, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(ListOpenIssuesAsync),
            repository,
            () => (IReadOnlyList<IssueSnapshot>)_issues.Values
                .Where(issue => issue.State == IssueState.Open)
                .OrderBy(issue => issue.Number)
                .Select(WithLabels)
                .ToList());

    public Task<IssueSnapshot?> FindIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(FindIssueAsync),
            repository,
            () => _issueReadFailures.TryGetValue(number.Value, out var failure)
                ? throw new InvalidOperationException(failure)
                : _issues.TryGetValue(number.Value, out var issue) ? WithLabels(issue) : null);

    public Task<IssueNumber?> FindIssueByMarkerAsync(
        RepositoryId repository, string marker, SecretSet secrets, CancellationToken ct) =>
        Enter<IssueNumber?>(
            nameof(FindIssueByMarkerAsync),
            repository,
            () => _issues.Values
                .Where(issue => !issue.IsPullRequest && issue.Author.Id == TokenUser.Id)
                .Where(issue => issue.Body.Contains(marker, StringComparison.Ordinal))
                .OrderBy(issue => issue.Number)
                .FirstOrDefault() is { } found
                ? new IssueNumber(found.Number)
                : null);

    public Task<IssueNumber> CreateIssueAsync(
        RepositoryId repository, IssueDraft draft, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(CreateIssueAsync),
            repository,
            () =>
            {
                var issue = new IssueSnapshot(
                    _nextNumber, draft.Title, draft.Body, IssueState.Open, TokenUser, [.. draft.Labels], IsPullRequest: false);
                AddIssue(issue);
                _createdIssues.Add(issue);
                return new IssueNumber(issue.Number);
            });

    public Task CloseIssueAsync(
        RepositoryId repository, IssueNumber number, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(CloseIssueAsync),
            repository,
            () =>
            {
                SetIssueState(number.Value, IssueState.Closed);
                _closedIssues.Add(number);
                return 0;
            });

    public async Task<IReadOnlyList<IssueCommentSnapshot>> ListCommentsAsync(
        RepositoryId repository, IssueNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct)
    {
        LastCommentsSince = since;
        if (BeforeListComments is { } hook)
        {
            await hook();
        }

        return await Enter(
            nameof(ListCommentsAsync),
            repository,
            () => (IReadOnlyList<IssueCommentSnapshot>)CommentsOf(number.Value)
                .OrderBy(comment => comment.CreatedAt)
                .ThenBy(comment => comment.Id)
                .ToList());
    }

    public Task<IReadOnlyList<ReviewSnapshot>> ListReviewsAsync(
        RepositoryId repository, PullRequestNumber number, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(ListReviewsAsync),
            repository,
            () => (IReadOnlyList<ReviewSnapshot>)(_reviews.GetValueOrDefault(number.Value) ?? [])
                .OrderBy(review => review.SubmittedAt)
                .ToList());

    public Task<IReadOnlyList<ReviewCommentSnapshot>> ListReviewCommentsAsync(
        RepositoryId repository, PullRequestNumber number, DateTimeOffset since, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(ListReviewCommentsAsync),
            repository,
            () => (IReadOnlyList<ReviewCommentSnapshot>)(_reviewComments.GetValueOrDefault(number.Value) ?? [])
                .Where(comment => comment.CreatedAt >= since)
                .OrderBy(comment => comment.CreatedAt)
                .ToList());

    public Task<long?> FindCommentAsync(
        RepositoryId repository, IssueNumber number, string marker, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(FindCommentAsync),
            repository,
            () => CommentsOf(number.Value)
                .FirstOrDefault(
                    comment => comment.Author.Id == TokenUser.Id && comment.Body.Contains(marker, StringComparison.Ordinal))
                ?.Id);

    public Task<long> CreateCommentAsync(
        RepositoryId repository, IssueNumber number, string body, SecretSet secrets, CancellationToken ct) =>
        Enter(
            nameof(CreateCommentAsync),
            repository,
            () =>
            {
                var id = _nextCommentId++;
                CommentsOf(number.Value).Add(new IssueCommentSnapshot(id, TokenUser, body, DateTimeOffset.UtcNow));
                if (!_posted.TryGetValue(number.Value, out var posted))
                {
                    _posted[number.Value] = posted = [];
                }

                posted.Add(body);
                return id;
            });

    public Task AddLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct) =>
        Enter(
            nameof(AddLabelsAsync),
            repository,
            () =>
            {
                if (!_labels.TryGetValue(number.Value, out var current))
                {
                    _labels[number.Value] = current = [];
                }

                current.AddRange(labels.Select(label => label.Value).Where(label => !current.Contains(label)));
                return 0;
            });

    public Task RemoveLabelsAsync(
        RepositoryId repository, IssueNumber number, IReadOnlyList<WritableLabel> labels, SecretSet secrets,
        CancellationToken ct) =>
        Enter(
            nameof(RemoveLabelsAsync),
            repository,
            () =>
            {
                foreach (var label in labels)
                {
                    _labels.GetValueOrDefault(number.Value)?.Remove(label.Value);
                }

                return 0;
            });

    private List<IssueCommentSnapshot> CommentsOf(int number)
    {
        if (!_comments.TryGetValue(number, out var comments))
        {
            _comments[number] = comments = [];
        }

        return comments;
    }

    private IssueSnapshot WithLabels(IssueSnapshot issue) => issue with { Labels = [.. LabelsOf(issue.Number)] };

    private Task<T> Enter<T>(string member, RepositoryId? repository, Func<T> action)
    {
        _calls[member] = _calls.GetValueOrDefault(member) + 1;
        return _memberFailures.TryGetValue((member, repository?.ToString()), out var message)
            ? Task.FromException<T>(new InvalidOperationException(message))
            : Task.FromResult(action());
    }
}
