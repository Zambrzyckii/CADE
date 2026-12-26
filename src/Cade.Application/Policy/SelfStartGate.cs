namespace Cade.Application.Policy;

public abstract record SelfStartGate
{
    public static readonly SelfStartGate Default = new Thresholds(MinimumPullRequests: 20, MinimumMergedAsIsPercent: 60);

    public sealed record Open : SelfStartGate;

    public sealed record Thresholds(int MinimumPullRequests, int MinimumMergedAsIsPercent) : SelfStartGate;
}
