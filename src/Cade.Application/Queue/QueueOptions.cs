namespace Cade.Application.Queue;

public sealed class QueueOptions
{
    public const string SectionName = "Cade:Queue";

    public int Concurrency { get; set; } = 2;

    public int LeaseSeconds { get; set; } = 60;

    public int RenewSeconds { get; set; } = 20;

    public int ReaperPollSeconds { get; set; } = 30;

    public int PollSeconds { get; set; } = 2;

    public int MergePollSeconds { get; set; } = 60;
}
