using Cade.Domain.Harness;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Night;

// What both runs of a night need to know about the job that owns them.
public sealed record NightJob(JobKey Key, RepositoryId Repository, BranchName BaseBranch, ProjectName Project, DateOnly Night);
