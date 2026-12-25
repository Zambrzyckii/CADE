using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

/// <summary>
/// WindowClosedAt is the end of the window and not the time it was read.
/// Request is the brief of the continuation, and it is empty when there is no text.
/// </summary>
public sealed record ReviewRound(
    TaskKey TaskKey, PullRequestNumber PullRequestNumber, DateTimeOffset WindowClosedAt, IReadOnlyList<ReviewText> Texts,
    string Request)
{
    public bool Started => Texts.Count > 0;

    public IReadOnlyList<long> ReviewerIds => [.. Texts.Select(text => text.Author.Id).Distinct().Order()];
}
