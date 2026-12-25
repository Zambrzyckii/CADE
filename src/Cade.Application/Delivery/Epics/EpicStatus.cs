using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery.Epics;

/// <summary>
/// ExpectedChildren is the number of children in the approved split, so an epic is not closed before all of them are ingested.
/// </summary>
public sealed record EpicStatus(
    TaskKey Epic, int Attempt, RepositoryId Repository, IssueNumber Issue, int ExpectedChildren,
    IReadOnlyList<TaskTitle> UnopenedChildren, IReadOnlyList<ChildStatus> Children);
