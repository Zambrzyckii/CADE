using Cade.Application.Agents;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Application.Workspaces;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddCadeApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<AgentProfileOptions, AgentProfileOptionsValidator>(
            configuration, AgentProfileOptions.AgentSectionName, named: true);
        services.AddValidatedOptions<AgentProfileOptions, AgentProfileOptionsValidator>(
            configuration, AgentProfileOptions.ReviewSectionName, named: true);
        services.AddValidatedOptions<SandboxOptions, SandboxOptionsValidator>(configuration, SandboxOptions.SectionName);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SandboxSession>();
        services.AddSingleton<RunEnvironment>();
        services.AddSingleton<AgentRunner>();
        services.AddSingleton<VerifierRunner>();
        services.AddSingleton<ILadderRung, ChecksRung>();
        services.AddSingleton<ILadderRung, IntegrityRung>();
        services.AddSingleton<ILadderRung, SizeLimitRung>();
        services.AddSingleton<ILadderRung, SpecificationGateRung>();
        services.AddSingleton<ILadderRung, ArchitectureRung>();
        services.AddSingleton<VerificationLadder>();
        services.AddSingleton<ProvenanceFactory>();
        services.AddSingleton<RunPreparation>();
        services.AddSingleton<RunPipeline>();
        services.AddSingleton<RunFinalizer>();
        services.AddSingleton<RunService>();
        services.AddSingleton<PullRequestPublisher>();
        services.AddSingleton<IOutboxHandler, PushBranchHandler>();
        services.AddSingleton<IOutboxHandler, OpenPullRequestHandler>();
        services.AddSingleton<IssueTargetResolver>();
        services.AddSingleton<IOutboxHandler, AddLabelsHandler>();
        services.AddSingleton<IOutboxHandler, RemoveLabelsHandler>();
        services.AddSingleton<IOutboxHandler, PostCommentHandler>();
        services.AddSingleton<OutboxDispatcher>();
        services.AddSingleton<CreateWorkspaceStep>();
        services.AddSingleton<RunAgentStep>();
        services.AddSingleton<CommitChangesStep>();
        services.AddSingleton<ScanCommitStep>();
        services.AddSingleton<FinishCommittedStep>();
        services.AddSingleton<RunReviewerStep>();
        services.AddSingleton(provider => new RunStepList(
            RunKind.Implement,
            [
                provider.GetRequiredService<CreateWorkspaceStep>(),
                provider.GetRequiredService<RunAgentStep>(),
                provider.GetRequiredService<CommitChangesStep>(),
                provider.GetRequiredService<ScanCommitStep>(),
                provider.GetRequiredService<FinishCommittedStep>(),
            ]));
        services.AddSingleton(provider => new RunStepList(
            RunKind.Fix,
            [
                provider.GetRequiredService<CreateWorkspaceStep>(),
                provider.GetRequiredService<RunAgentStep>(),
                provider.GetRequiredService<CommitChangesStep>(),
                provider.GetRequiredService<ScanCommitStep>(),
                provider.GetRequiredService<FinishCommittedStep>(),
            ]));
        services.AddSingleton(provider => new RunStepList(RunKind.Review, [provider.GetRequiredService<RunReviewerStep>()]));

        services.AddSingleton<ITaskStage, RunningStage>();
        services.AddSingleton<ITaskStage, VerifyingStage>();
        services.AddSingleton<ITaskStage, ReviewingStage>();
        services.AddSingleton<ITaskStage, FixingStage>();
        services.AddSingleton<ITaskStage, GatedStage>();
        services.AddSingleton<TaskPipeline>();

        return services;
    }

    public static IServiceCollection AddCadeQueue(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<QueueOptions, QueueOptionsValidator>(configuration, QueueOptions.SectionName);

        services.AddSingleton<QueueWorker>();
        services.AddSingleton<Reaper>();
        services.AddSingleton<StartupSweep>();
        services.AddSingleton<MergeObserver>();
        return services;
    }

    public static IServiceCollection AddCadeIntake(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<IntakeOptions, IntakeOptionsValidator>(configuration, IntakeOptions.SectionName);
        services.AddSingleton<IssuePoller>();
        return services;
    }

    public static IServiceCollection AddMirrorLock(this IServiceCollection services) =>
        services.Decorate<IWorkspaceStore>(
            (provider, inner) => new MirrorLockedWorkspaceStore(inner, provider.GetRequiredService<IRepositoryLock>()));

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key) =>
        services.AddSingleton(new RequiredSecret(key));
}
