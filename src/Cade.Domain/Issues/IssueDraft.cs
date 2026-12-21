namespace Cade.Domain.Issues;

public sealed record IssueDraft(string Title, string Body, IReadOnlyList<string> Labels);
