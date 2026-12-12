using Cade.Application.Agents;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Domain.Secrets;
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

    public static IServiceCollection AddCadeApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SandboxSession>();
        services.AddSingleton<AgentRunner>();
        services.AddSingleton<ProvenanceFactory>();
        services.AddSingleton<RunPreparation>();
        services.AddSingleton<RunPipeline>();
        services.AddSingleton<RunFinalizer>();
        services.AddSingleton<RunService>();
        foreach (var step in StageZeroSteps)
        {
            services.AddSingleton(typeof(IRunStep), step);
        }

        return services;
    }

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key) =>
        services.AddSingleton(new RequiredSecret(key));
}
