using Cade.Domain.Harness;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Night.JobRuns;

public sealed record NightJob(JobKey Key, RepositoryId Repository, BranchName BaseBranch, ProjectName Project, DateOnly Night);
