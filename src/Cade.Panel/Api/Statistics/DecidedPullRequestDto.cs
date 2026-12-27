namespace Cade.Panel.Api.Statistics;

// Decision is as-is, changed or closed.
internal sealed record DecidedPullRequestDto(int Number, string Decision);
