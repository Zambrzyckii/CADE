namespace Cade.Application.Runs.Steps;

public interface IRunStep
{
    Task<StepResult> RunAsync(RunContext context, CancellationToken ct);
}
