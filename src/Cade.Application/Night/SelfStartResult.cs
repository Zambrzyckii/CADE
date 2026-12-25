namespace Cade.Application.Night;

/// <summary>
/// Total and MergedAsIs count the decisions the check read, so both are 0 for a gate that the policy leaves open.
/// SharePercent is rounded down and is null when Total is 0.
/// </summary>
public sealed record SelfStartResult(bool IsOpen, int Total, int MergedAsIs, int? SharePercent, string Rule);
