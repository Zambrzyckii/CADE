using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode.Answers.Verdict;

internal sealed record FindingDto(string Text, string? Path = null)
{
    public ReviewFinding ToFinding() => new(Text: Text, Path: Path);
}
