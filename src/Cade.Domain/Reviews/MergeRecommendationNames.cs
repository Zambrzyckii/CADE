namespace Cade.Domain.Reviews;

public static class MergeRecommendationNames
{
    private static readonly EnumNames<MergeRecommendation> Table = new(new Dictionary<MergeRecommendation, string>
    {
        [MergeRecommendation.MergeAsIs] = "merge_as_is",
        [MergeRecommendation.NeedsOwner] = "needs_owner",
    });

    public static string Name(MergeRecommendation recommendation) => Table.Name(recommendation);

    public static MergeRecommendation Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out MergeRecommendation recommendation) => Table.TryParse(name, out recommendation);
}
