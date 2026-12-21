using Cade.Domain;

namespace Cade.Application.Queue;

public static class ContinuationSourceNames
{
    private static readonly EnumNames<ContinuationSource> Table = new(new Dictionary<ContinuationSource, string>
    {
        [ContinuationSource.Owner] = "owner",
        [ContinuationSource.ExternalReview] = "external_review",
    });

    public static string Name(ContinuationSource source) => Table.Name(source);

    public static ContinuationSource Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out ContinuationSource source) => Table.TryParse(name, out source);
}
