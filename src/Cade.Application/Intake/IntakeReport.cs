namespace Cade.Application.Intake;

/// <summary>
/// Issues counts the owner's open issues with the start label that are not pull requests, whether or not they have a task.
/// A repository whose ingest the harness preflight skipped counts none.
/// Closed counts the tasks that the pass moved to closed.
/// </summary>
public sealed record IntakeReport(int Issues, int Enqueued, int NotReady, int Closed)
{
    public IntakeReport Plus(IntakeReport other) =>
        new(Issues + other.Issues, Enqueued + other.Enqueued, NotReady + other.NotReady, Closed + other.Closed);
}
