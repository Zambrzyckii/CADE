namespace Cade.Adapters.ClaudeCode;

internal static class ReviewVerdictSchema
{
    // The one statement of a verdict's shape, which Claude Code gets with --json-schema. The DTOs of VerdictReader
    // mirror it, so a change here must be made in them too.
    public const string Json =
        """{"type":"object","additionalProperties":false,"required":"""
        + """["decision","reasons","recommendation","findings"],"properties":"""
        + """{"decision":{"type":"string","enum":["approve","request_changes"]},"reasons":"""
        + """{"type":"array","items":{"type":"string"}},"recommendation":"""
        + """{"type":"string","enum":["merge_as_is","needs_owner"]},"findings":"""
        + """{"type":"array","items":{"type":"object","additionalProperties":false,"required":["text"],"properties":"""
        + """{"text":{"type":"string"},"path":{"type":"string"}}}}}}""";
}
