using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode;

internal static class VerdictReader
{
    public static ReviewVerdict? Read(JsonElement output)
    {
        if (output.ValueKind != JsonValueKind.Object
            || output.EnumerateObject().Count() != 4
            || !TryReadDecision(output, out var decision)
            || !TryReadRecommendation(output, out var recommendation)
            || !TryReadReasons(output, out var reasons)
            || !TryReadFindings(output, out var findings))
        {
            return null;
        }

        return ReviewVerdict.TryCreate(
            approval: decision, reasons: reasons, recommendation: recommendation, findings: findings, verdict: out var verdict,
            problem: out _)
            ? verdict
            : null;
    }

    private static bool TryReadDecision(JsonElement output, out ReviewApproval decision)
    {
        decision = default;
        return StreamJsonParser.GetString(output, "decision") is { } name
            && ReviewApprovalNames.TryParse(name, out decision);
    }

    private static bool TryReadRecommendation(JsonElement output, out MergeRecommendation recommendation)
    {
        recommendation = default;
        return StreamJsonParser.GetString(output, "recommendation") is { } name
            && MergeRecommendationNames.TryParse(name, out recommendation);
    }

    private static bool TryReadReasons(JsonElement output, out List<string> reasons)
    {
        reasons = [];
        if (!StreamJsonParser.TryGetProperty(output, "reasons", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (StreamJsonParser.ReadString(item) is not { } reason)
            {
                return false;
            }

            reasons.Add(reason);
        }

        return true;
    }

    private static bool TryReadFindings(JsonElement output, out List<ReviewFinding> findings)
    {
        findings = [];
        if (!StreamJsonParser.TryGetProperty(output, "findings", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !TryReadFinding(item, out var finding))
            {
                return false;
            }

            findings.Add(finding);
        }

        return true;
    }

    private static bool TryReadFinding(JsonElement item, [NotNullWhen(true)] out ReviewFinding? finding)
    {
        finding = null;
        var hasPath = StreamJsonParser.TryGetProperty(item, "path", out var pathElement);
        if (item.EnumerateObject().Count() != (hasPath ? 2 : 1)
            || StreamJsonParser.GetString(item, "text") is not { } text)
        {
            return false;
        }

        string? path = null;
        if (hasPath && (path = StreamJsonParser.ReadString(pathElement)) is null)
        {
            return false;
        }

        finding = new ReviewFinding(text, path);
        return true;
    }
}
