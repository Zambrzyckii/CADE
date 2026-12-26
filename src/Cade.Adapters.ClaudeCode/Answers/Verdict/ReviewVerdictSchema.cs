namespace Cade.Adapters.ClaudeCode.Answers.Verdict;

internal static class ReviewVerdictSchema
{
    /// <summary>The DTOs of <see cref="VerdictReader"/> mirror this schema, so a change here is made in them too.</summary>
    public const string Json =
        """{"type":"object","additionalProperties":false,"required":"""
        + """["decision","reasons","recommendation","findings"],"properties":"""
        + """{"decision":{"type":"string","enum":["approve","request_changes"]},"reasons":"""
        + """{"type":"array","items":{"type":"string"}},"recommendation":"""
        + """{"type":"string","enum":["merge_as_is","needs_owner"]},"findings":"""
        + """{"type":"array","items":{"type":"object","additionalProperties":false,"required":["text"],"properties":"""
        + """{"text":{"type":"string"},"path":{"type":"string"}}}}}}""";
}
