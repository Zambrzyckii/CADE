using Cade.Application.Intake;
using Cade.Domain.Repositories;

namespace Cade.Application.Queue;

public sealed record ContinuedPullRequest(
    int Number, CommitId LastPushed, string Request, PullRequestStatus State, OwnerCommandKind? LastCommand);
