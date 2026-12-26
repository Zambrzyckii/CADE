namespace Cade.Adapters.ClaudeCode.StreamJson;

internal sealed record ToolInputDto(
    string? Command,
    string? FilePath,
    string? NotebookPath,
    string? Path,
    string? Pattern,
    string? Url,
    string? Query,
    string? Description)
{
    public string? Detail => Command ?? FilePath ?? NotebookPath ?? Path ?? Pattern ?? Url ?? Query ?? Description;
}
