namespace Cade.Application.Delivery.PullRequests;

internal sealed record PullRequestBodyParts(
    IReadOnlyList<string> Head, string TaskText, List<string>? Files, IReadOnlyList<string> Evidence);
