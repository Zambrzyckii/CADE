using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

// ExpectedChildren is the number of children in the approved split, so an epic whose children are not all ingested yet
// is not closed. UnopenedChildren are the titles of the children in it whose issue CADE gave up opening.
public sealed record EpicStatus(
    TaskKey Epic, int Attempt, RepositoryId Repository, IssueNumber Issue, int ExpectedChildren,
    IReadOnlyList<TaskTitle> UnopenedChildren, IReadOnlyList<ChildStatus> Children);
