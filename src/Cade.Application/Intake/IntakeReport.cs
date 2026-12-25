namespace Cade.Application.Intake;

public sealed record IntakeReport(int Issues, int Enqueued, int NotReady, int Closed)
{
    public IntakeReport Plus(IntakeReport other) =>
        new(Issues + other.Issues, Enqueued + other.Enqueued, NotReady + other.NotReady, Closed + other.Closed);
}
