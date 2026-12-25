using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

/// <summary>
/// ExpectedChildren is the number of children in the approved split, so an epic is not closed before all of them are ingested.
/// UnopenedChildren are the titles of the children whose issue CADE gave up opening.
/// </summary>
public sealed record EpicStatus(
    TaskKey Epic, int Attempt, RepositoryId Repository, IssueNumber Issue, int ExpectedChildren,
    IReadOnlyList<TaskTitle> UnopenedChildren, IReadOnlyList<ChildStatus> Children);
