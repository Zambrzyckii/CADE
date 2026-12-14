namespace Cade.Application.Intake;

public sealed class IntakeOptions
{
    public const string SectionName = "Cade:Intake";

    public const int MinimumPollSeconds = 30;

    public int PollSeconds { get; set; } = 60;

    public List<IntakeRepository> Repositories { get; set; } = [];
}
