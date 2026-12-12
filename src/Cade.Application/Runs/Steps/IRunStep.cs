namespace Cade.Application.Runs.Steps;

public interface IRunStep
{
    Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct);
}
