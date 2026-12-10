namespace Apss.Worker.Delivery;

public sealed record PullRequestDraft(string Owner, string Repo, string Head, string Base, string Title, string Body);
