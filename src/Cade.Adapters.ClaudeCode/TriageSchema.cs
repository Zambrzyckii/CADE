namespace Cade.Adapters.ClaudeCode;

internal static class TriageSchema
{
    // The one statement of a triage's shape, which Claude Code gets with --json-schema. The DTOs of TriageReader mirror it,
    // so a change here must be made in them too.
    public const string Json =
        """{"type":"object","additionalProperties":false,"required":["verdicts"],"properties":{"verdicts":"""
        + """{"type":"array","items":{"type":"object","additionalProperties":false,"required":"""
        + """["finding_id","verdict","reason"],"properties":{"finding_id":{"type":"integer"},"verdict":"""
        + """{"type":"string","enum":["file","reject","duplicate"]},"reason":{"type":"string"},"issue":"""
        + """{"type":"object","additionalProperties":false,"required":"""
        + """["title","goal","acceptance_criteria","kind"],"properties":{"title":{"type":"string"},"goal":"""
        + """{"type":"string"},"acceptance_criteria":{"type":"string"},"kind":"""
        + """{"type":"string","enum":["spec","feature","fix","chore"]},"area":{"type":"string"},"out_of_scope":"""
        + """{"type":"string"}}},"duplicate_of_finding_id":{"type":"integer"},"duplicate_of_issue":"""
        + """{"type":"integer"}}}}}}""";
}
