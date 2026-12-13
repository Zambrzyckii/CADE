using Cade.Application.Agents;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Application.Tasks;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Application;

public static class ApplicationServiceCollectionExtensions
{
    private const string NotRun = "not run in this version";

    public static IServiceCollection AddCadeApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AgentOptions>()
            .Bind(configuration.GetSection(AgentOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Model), $"{AgentOptions.SectionName}:Model must not be empty.")
            .Validate(options => options.MaxTurns >= 1, $"{AgentOptions.SectionName}:MaxTurns must be at least 1.")
            .Validate(options => options.MaxBudgetUsd > 0, $"{AgentOptions.SectionName}:MaxBudgetUsd must be above 0.")
            .Validate(options => options.TimeoutSeconds >= 1, $"{AgentOptions.SectionName}:TimeoutSeconds must be at least 1.")
            .ValidateOnStart();
        services.AddOptions<SandboxOptions>()
            .Bind(configuration.GetSection(SandboxOptions.SectionName))
            .Validate(options => IsImageReference(options.Image), $"{SandboxOptions.SectionName}:Image must be a valid image reference.")
            .Validate(options => options.MemoryBytes > 0, $"{SandboxOptions.SectionName}:MemoryBytes must be above 0.")
            .Validate(options => options.Cpus > 0, $"{SandboxOptions.SectionName}:Cpus must be above 0.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SandboxSession>();
        services.AddSingleton<AgentRunner>();
        services.AddSingleton<ProvenanceFactory>();
        services.AddSingleton<RunPreparation>();
        services.AddSingleton<RunPipeline>();
        services.AddSingleton<RunFinalizer>();
        services.AddSingleton<RunService>();
        services.AddSingleton<PullRequestPublisher>();
        services.AddSingleton<IOutboxHandler, PushBranchHandler>();
        services.AddSingleton<IOutboxHandler, OpenPullRequestHandler>();
        services.AddSingleton<OutboxDispatcher>();
        services.AddSingleton<CreateWorkspaceStep>();
        services.AddSingleton<RunAgentStep>();
        services.AddSingleton<CommitChangesStep>();
        services.AddSingleton<ScanCommitStep>();
        services.AddSingleton<FinishCommittedStep>();
        services.AddSingleton(provider => new RunStepList(
            RunKind.Implement,
            [
                provider.GetRequiredService<CreateWorkspaceStep>(),
                provider.GetRequiredService<RunAgentStep>(),
                provider.GetRequiredService<CommitChangesStep>(),
                provider.GetRequiredService<ScanCommitStep>(),
                provider.GetRequiredService<FinishCommittedStep>(),
            ]));

        services.AddSingleton<ITaskStep, ImplementStep>();
        services.AddSingleton<ITaskStep>(new PassThroughStep(TaskState.Verifying, TaskState.Reviewing, new StepNote("Verification", NotRun)));
        services.AddSingleton<ITaskStep>(new PassThroughStep(TaskState.Reviewing, TaskState.Gated, new StepNote("Review", NotRun)));
        services.AddSingleton<ITaskStep>(new PassThroughStep(TaskState.Gated, TaskState.Delivering, new StepNote("Policy gate", NotRun)));
        services.AddSingleton<TaskPipeline>();

        return services;
    }

    public static IServiceCollection AddMirrorLock(this IServiceCollection services) =>
        services.Decorate<IWorkspaceStore>(
            (provider, inner) => new MirrorLockedWorkspaceStore(inner, provider.GetRequiredService<IRepositoryLock>()));

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key) =>
        services.AddSingleton(new RequiredSecret(key));

    private static bool IsImageReference(string value)
    {
        try
        {
            ImageReference.Parse(value);
            return true;
        }
        catch (InvalidInputException)
        {
            return false;
        }
    }
}
