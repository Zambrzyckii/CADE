using Cade.Domain.Reviews;

namespace Cade.Adapters.Postgres.Delivery;

internal static class MergeRecommendationNames
{
    public static string ToDb(MergeRecommendation recommendation) => recommendation switch
    {
        MergeRecommendation.MergeAsIs => "merge_as_is",
        MergeRecommendation.NeedsOwner => "needs_owner",
        _ => throw new ArgumentOutOfRangeException(nameof(recommendation), recommendation, null),
    };

    public static MergeRecommendation Parse(string value)
    {
        foreach (var recommendation in Enum.GetValues<MergeRecommendation>())
        {
            if (ToDb(recommendation) == value)
            {
                return recommendation;
            }
        }

        throw new InvalidOperationException($"Unknown merge recommendation '{value}' in the database.");
    }
}
