namespace Cade.Application.Delivery;

// Quoted marks a result that holds text CADE did not write, such as a check summary built from agent paths. The pull
// request body shows it inside a code span.
public sealed record StepNote(string Step, string Result)
{
    public bool Quoted { get; init; }
}
