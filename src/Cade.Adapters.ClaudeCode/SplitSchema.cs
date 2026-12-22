namespace Cade.Adapters.ClaudeCode;

internal static class SplitSchema
{
    // The one statement of a split's shape, which Claude Code gets with --json-schema. The DTOs of SplitReader mirror it,
    // so a change here must be made in them too.
    public const string Json =
        """{"type":"object","additionalProperties":false,"required":["children"],"properties":{"children":"""
        + """{"type":"array","items":{"type":"object","additionalProperties":false,"required":"""
        + """["title","goal","acceptance_criteria","kind","depends_on"],"properties":"""
        + """{"title":{"type":"string"},"goal":{"type":"string"},"acceptance_criteria":{"type":"string"},"kind":"""
        + """{"type":"string","enum":["spec","feature","fix","chore"]},"area":{"type":"string"},"out_of_scope":"""
        + """{"type":"string"},"depends_on":{"type":"array","items":{"type":"integer"}}}}}}}""";
}
