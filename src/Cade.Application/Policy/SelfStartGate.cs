namespace Cade.Application.Policy;

// Whether CADE may sweep a repository and file findings on its own.
public abstract record SelfStartGate
{
    public static readonly SelfStartGate Default = new Thresholds(MinimumPullRequests: 20, MinimumMergedAsIsPercent: 60);

    public sealed record Open : SelfStartGate;

    public sealed record Thresholds(int MinimumPullRequests, int MinimumMergedAsIsPercent) : SelfStartGate;
}
