using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Cade.Domain.Errors;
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

        try
        {
            return ReviewVerdict.Create(decision, reasons, recommendation, findings);
        }
        catch (InvalidInputException)
        {
            return null;
        }
    }

    private static bool TryReadDecision(JsonElement output, out ReviewApproval decision)
    {
        decision = default;
        switch (StreamJsonParser.GetString(output, "decision"))
        {
            case "approve":
                decision = ReviewApproval.Approve;
                return true;
            case "request_changes":
                decision = ReviewApproval.RequestChanges;
                return true;
            default:
                return false;
        }
    }

    private static bool TryReadRecommendation(JsonElement output, out MergeRecommendation recommendation)
    {
        recommendation = default;
        switch (StreamJsonParser.GetString(output, "recommendation"))
        {
            case "merge_as_is":
                recommendation = MergeRecommendation.MergeAsIs;
                return true;
            case "needs_owner":
                recommendation = MergeRecommendation.NeedsOwner;
                return true;
            default:
                return false;
        }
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
