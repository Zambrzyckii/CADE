using Cade.Domain.Issues;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel.Items;

public sealed record CopiedItem(
    RepositoryItemId Id, RepositoryItemKind Kind, RepositoryItemState State, string Title, HostUser Author, bool ByOwner,
    IReadOnlyList<string> Labels, DateTimeOffset ChangedAt, PullRequestDetail? PullRequest, CommitChecksStatus? Checks,
    TaskKey? Task, bool IsFinding, bool HasOpenFinding);
