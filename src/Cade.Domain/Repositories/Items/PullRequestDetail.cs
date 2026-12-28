namespace Cade.Domain.Repositories.Items;

public sealed record PullRequestDetail(CommitId Head, string HeadBranch, string BaseBranch, bool IsDraft);
