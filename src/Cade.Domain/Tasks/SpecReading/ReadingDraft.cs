namespace Cade.Domain.Tasks.SpecReading;

internal sealed class ReadingDraft
{
    public List<string> Problems { get; } = [];

    public TaskTitle? Title { get; set; }

    public TaskKind Kind { get; set; }

    public TaskId? Parent { get; set; }

    public IReadOnlyList<TaskId> DependsOn { get; set; } = [];
}
