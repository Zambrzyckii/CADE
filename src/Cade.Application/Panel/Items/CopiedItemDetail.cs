namespace Cade.Application.Panel.Items;

public sealed record CopiedItemDetail(CopiedItem Item, string Body, IReadOnlyList<string> RepositoryLabels);
