namespace Cade.Domain.Repositories.PullRequests;

public enum MergeDecision
{
    MergedAsIs,
    MergedAfterChanges,
    Closed,
}
