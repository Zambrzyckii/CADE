namespace Cade.Adapters.Local.Harness;

internal abstract record SelfStartDocument
{
    public sealed record Open : SelfStartDocument;

    public sealed record Thresholds(int MinimumPullRequests, int MinimumMergedAsIsPercent) : SelfStartDocument;
}
