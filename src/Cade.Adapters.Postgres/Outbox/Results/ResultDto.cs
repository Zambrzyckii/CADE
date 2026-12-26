namespace Cade.Adapters.Postgres.Outbox.Results;

internal sealed record ResultDto(int? Issue, long? CommentId, PullRequestResultDto? PullRequest);
