namespace Cade.Application.Intake;

public sealed class IntakeOptions
{
    public const string SectionName = "Cade:Intake";

    public int PollSeconds { get; set; } = 60;

    public List<IntakeRepository> Repositories { get; set; } = [];
}
