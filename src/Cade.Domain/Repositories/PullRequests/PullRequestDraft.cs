using Cade.Domain.Tasks;

namespace Cade.Domain.Repositories.PullRequests;

public sealed record PullRequestDraft(RepositoryId Repository, AgentBranch Head, BranchName Base, TaskTitle Title, string Body);
