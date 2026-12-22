using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

// ExpectedChildren is the number of children in the approved split, so an epic whose children are not all ingested yet
// is not closed.
public sealed record EpicStatus(
    TaskKey Epic, int Attempt, RepositoryId Repository, IssueNumber Issue, int ExpectedChildren,
    IReadOnlyList<ChildStatus> Children);
