using Cade.Domain.Repositories.Items;

namespace Cade.Panel.Api.Repositories;

internal sealed record PullRequestFactsDto(string HeadBranch, string BaseBranch, string Head, bool Draft, string? Checks)
{
    public static PullRequestFactsDto For(PullRequestDetail pullRequest, CommitChecksStatus? checks) => new(
        HeadBranch: pullRequest.HeadBranch,
        BaseBranch: pullRequest.BaseBranch,
        Head: pullRequest.Head.Value,
        Draft: pullRequest.IsDraft,
        Checks: checks is { } read ? CommitChecksStatusNames.Name(read) : null);
}
