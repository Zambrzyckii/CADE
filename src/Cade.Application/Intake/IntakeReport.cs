namespace Cade.Application.Intake;

// Issues counts the owner's open issues that carry the start label and are not pull requests, whether or not they
// already have a task, except in a repository whose ingest the harness preflight skipped, which counts none. Closed
// counts the tasks that the pass moved to closed.
public sealed record IntakeReport(int Issues, int Enqueued, int NotReady, int Closed)
{
    public IntakeReport Plus(IntakeReport other) =>
        new(Issues + other.Issues, Enqueued + other.Enqueued, NotReady + other.NotReady, Closed + other.Closed);
}
