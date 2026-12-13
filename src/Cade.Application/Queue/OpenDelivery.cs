using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record OpenDelivery(long TaskId, TaskId Task, RepositoryId Repository, int PullRequestNumber, CommitId PushedCommit);
