using Cade.Application.Agents;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Application;

public static class ApplicationServiceCollectionExtensions
{
    private static readonly Type[] StageZeroSteps =
    [
        typeof(CreateWorkspaceStep),
        typeof(RunAgentStep),
        typeof(CommitChangesStep),
        typeof(ScanCommitStep),
        typeof(PushBranchStep),
        typeof(OpenPullRequestStep),
    ];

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
        foreach (var step in StageZeroSteps)
        {
            services.AddSingleton(typeof(IRunStep), step);
        }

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
