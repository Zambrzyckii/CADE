namespace Cade.Adapters.ClaudeCode.Answers.Split;

internal static class SplitSchema
{
    /// <summary>The DTOs of <see cref="SplitReader"/> mirror this schema, so a change here is made in them too.</summary>
    public const string Json =
        """{"type":"object","additionalProperties":false,"required":["children"],"properties":{"children":"""
        + """{"type":"array","items":{"type":"object","additionalProperties":false,"required":"""
        + """["title","goal","acceptance_criteria","kind","depends_on"],"properties":"""
        + """{"title":{"type":"string"},"goal":{"type":"string"},"acceptance_criteria":{"type":"string"},"kind":"""
        + """{"type":"string","enum":["spec","feature","fix","chore"]},"area":{"type":"string"},"out_of_scope":"""
        + """{"type":"string"},"depends_on":{"type":"array","items":{"type":"integer"}}}}}}}""";
}
