using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Delivery.Epics;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.Failures;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Intake.Labels;
using Cade.Application.Night;
using Cade.Application.Night.JobRuns;
using Cade.Application.Night.Sweep;
using Cade.Application.Night.Triage;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Items;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Cade.Application.RepositoryCopy;
using Cade.Application.Runs;
using Cade.Application.Runs.Events;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Kinds.Fix;
using Cade.Application.Runs.Kinds.Implement;
using Cade.Application.Runs.Kinds.Plan;
using Cade.Application.Runs.Kinds.Review;
using Cade.Application.Runs.Kinds.Sweep;
using Cade.Application.Runs.Kinds.Triage;
using Cade.Application.Runs.Preparation;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;
using Cade.Application.Secrets;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Application.Telemetry;
using Cade.Application.Verification.Checks;
using Cade.Application.Verification.Ladder;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Application.Workspaces;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddCadeApplication(this IServiceCollection services, IConfiguration configuration)
    {
        foreach (var section in AgentProfileOptions.SectionNames)
        {
            services.AddValidatedOptions<AgentProfileOptions, AgentProfileOptionsValidator>(configuration, section, named: true);
        }

        services.AddValidatedOptions<SandboxOptions, SandboxOptionsValidator>(configuration, SandboxOptions.SectionName);
        services.AddValidatedOptions<SpanStoreOptions, SpanStoreOptionsValidator>(configuration, SpanStoreOptions.SectionName);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRunEvents, NoRunEvents>();
        services.TryAddSingleton<IRoleSettingsStore, NoRoleSettingsStore>();
        services.AddSingleton<RoleProfiles>();
        services.AddRunFlow();
        services.AddVerification();
        services.AddOutboxHandlers();
        services.AddTaskStages();
        services.AddNight(configuration);

        return services;
    }

    public static IServiceCollection AddCadeQueue(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<QueueOptions, QueueOptionsValidator>(configuration, QueueOptions.SectionName);
        services.AddValidatedOptions<DeliveryOptions, DeliveryOptionsValidator>(configuration, DeliveryOptions.SectionName);

        services.AddSingleton<QueueWorker>();
        services.AddSingleton<Reaper>();
        services.AddSingleton<StartupSweep>();
        services.AddSingleton<EpicLifecycle>();
        services.AddSingleton<ReviewRounds>();
        services.AddSingleton<MergeObserver>();
        return services;
    }

    public static IServiceCollection AddCadeIntake(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<IntakeOptions, IntakeOptionsValidator>(configuration, IntakeOptions.SectionName);
        services.AddSingleton<HarnessPreflight>();
        services.AddSingleton<IssueIngest>();
        services.AddSingleton<IssueClosures>();
        services.AddSingleton<FindingVerdicts>();
        services.AddSingleton<FailureReports>();
        services.AddSingleton<LabelRepairs>();
        services.AddSingleton<OwnerCommands>();
        services.AddSingleton<IssuePoller>();
        return services;
    }

    public static IServiceCollection AddCadeRepositoryCopy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<RepositoryCopyOptions, RepositoryCopyOptionsValidator>(
            configuration, RepositoryCopyOptions.SectionName);
        services.AddSingleton<RepositoryCopier>();
        return services;
    }

    public static IServiceCollection AddCadePanel(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IRunEventSource, NoRunEventSource>();
        services.AddSingleton<RunEventLog>();
        return services;
    }

    public static IServiceCollection AddMirrorLock(this IServiceCollection services) =>
        services.Decorate<IWorkspaceStore>((provider, inner) =>
            new MirrorLockedWorkspaceStore(inner, provider.GetRequiredService<IRepositoryLock>()));

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key) =>
        services.AddSingleton(new RequiredSecret(key));

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key, object serviceKey) =>
        services.AddKeyedSingleton(serviceKey, new RequiredSecret(key));

    private static IServiceCollection AddRunFlow(this IServiceCollection services)
    {
        services.AddSingleton<SandboxSession>();
        services.AddSingleton<RunEnvironment>();
        services.AddSingleton<AgentRunner>();
        services.AddSingleton<VerifierRunner>();
        services.AddSingleton<ProvenanceFactory>();
        services.AddSingleton<RunPreparation>();
        services.AddSingleton<RunPipeline>();
        services.AddSingleton<RunFinalizer>();
        services.AddSingleton<RunService>();
        services.AddSingleton<CreateWorkspaceStep>();
        services.AddSingleton<RunAgentStep>();
        services.AddSingleton<KeepDocumentStep>();
        services.AddSingleton<CommitChangesStep>();
        services.AddSingleton<ScanCommitStep>();
        services.AddSingleton<FinishCommittedStep>();
        services.AddSingleton<FinishSweptStep>();
        services.AddRunKind<ImplementKind>();
        services.AddRunKind<FixKind>();
        services.AddRunKind<ReviewKind>();
        services.AddRunKind<PlanKind>();
        services.AddRunKind<SweepKind>();
        services.AddRunKind<TriageKind>();
        return services;
    }

    // Registered as itself too, because one kind takes the steps of another, as the fix kind does.
    private static IServiceCollection AddRunKind<TKind>(this IServiceCollection services) where TKind : RunKindDefinition
    {
        services.AddSingleton<TKind>();
        services.AddSingleton<RunKindDefinition>(provider => provider.GetRequiredService<TKind>());
        return services;
    }

    private static IServiceCollection AddVerification(this IServiceCollection services)
    {
        services.AddSingleton<ILadderRung, ChecksRung>();
        services.AddSingleton<ILadderRung, IntegrityRung>();
        services.AddSingleton<ILadderRung, SizeLimitRung>();
        services.AddSingleton<ILadderRung, SpecificationGateRung>();
        services.AddSingleton<ILadderRung, ArchitectureRung>();
        services.AddSingleton<VerificationLadder>();
        return services;
    }

    private static IServiceCollection AddOutboxHandlers(this IServiceCollection services)
    {
        services.AddSingleton<PullRequestPublisher>();
        services.AddSingleton<IssueTargetResolver>();
        services.AddSingleton<IOutboxHandler, PushBranchHandler>();
        services.AddSingleton<IOutboxHandler, OpenPullRequestHandler>();
        services.AddSingleton<IOutboxHandler, AddLabelsHandler>();
        services.AddSingleton<IOutboxHandler, RemoveLabelsHandler>();
        services.AddSingleton<IOutboxHandler, PostCommentHandler>();
        services.AddSingleton<IOutboxHandler, CreateIssueHandler>();
        services.AddSingleton<IOutboxHandler, CloseIssueHandler>();
        services.AddSingleton<IOutboxHandler, PostCommandHandler>();
        services.AddSingleton<IOutboxHandler, CloseIssueSilentlyHandler>();
        services.AddSingleton<IOutboxHandler, MergePullRequestHandler>();
        services.AddSingleton<IOutboxHandler, ClosePullRequestHandler>();
        services.AddSingleton<IOutboxHandler, PostOwnerCommentHandler>();
        services.AddSingleton<IOutboxHandler, ChangeLabelsHandler>();
        services.AddSingleton<IOutboxHandler, StartIssueHandler>();
        services.AddSingleton<ItemActionRunner>();
        services.AddSingleton<OutboxDispatcher>();
        return services;
    }

    private static IServiceCollection AddTaskStages(this IServiceCollection services)
    {
        services.AddSingleton<ITaskStage, RunningStage>();
        services.AddSingleton<ITaskStage, VerifyingStage>();
        services.AddSingleton<ITaskStage, ReviewingStage>();
        services.AddSingleton<ITaskStage, FixingStage>();
        services.AddSingleton<ITaskStage, GatedStage>();
        services.AddSingleton<TaskPipeline>();
        return services;
    }

    // Needs AddCadeIntake too, for the list of repositories and the harness preflight.
    private static IServiceCollection AddNight(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<NightOptions, NightOptionsValidator>(configuration, NightOptions.SectionName);

        services.AddSingleton<SelfStartCheck>();
        services.AddSingleton<FindingFiling>();
        services.AddSingleton<NightRuns>();
        services.AddSingleton<SweepRuns>();
        services.AddSingleton<TriageRuns>();
        services.AddSingleton<NightLoop>();
        return services;
    }
}
