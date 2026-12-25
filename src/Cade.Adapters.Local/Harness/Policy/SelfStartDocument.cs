namespace Cade.Adapters.Local.Harness.Policy;

internal abstract record SelfStartDocument
{
    public sealed record Open : SelfStartDocument;

    public sealed record Thresholds(int MinimumPullRequests, int MinimumMergedAsIsPercent) : SelfStartDocument;
}
