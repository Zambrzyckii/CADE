using Cade.Application.Agents;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Reviews;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Application.Tasks;
using Cade.Application.Verification;
using Cade.Application.Verification.Rungs;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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
        services.AddOptions<ReviewOptions>()
            .Bind(configuration.GetSection(ReviewOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Model), $"{ReviewOptions.SectionName}:Model must not be empty.")
            .Validate(options => options.MaxTurns >= 1, $"{ReviewOptions.SectionName}:MaxTurns must be at least 1.")
            .Validate(options => options.MaxBudgetUsd > 0, $"{ReviewOptions.SectionName}:MaxBudgetUsd must be above 0.")
            .Validate(options => options.TimeoutSeconds >= 1, $"{ReviewOptions.SectionName}:TimeoutSeconds must be at least 1.")
            .ValidateOnStart();
        services.AddOptions<SandboxOptions>()
            .Bind(configuration.GetSection(SandboxOptions.SectionName))
            .Validate(options => IsImageReference(options.Image), $"{SandboxOptions.SectionName}:Image must be a valid image reference.")
            .Validate(options => options.MemoryBytes > 0, $"{SandboxOptions.SectionName}:MemoryBytes must be above 0.")
            .Validate(options => options.Cpus > 0, $"{SandboxOptions.SectionName}:Cpus must be above 0.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SandboxSession>();
        services.AddSingleton<RunEnvironment>();
        services.AddSingleton<AgentRunner>();
        services.AddSingleton<VerifierRunner>();
        services.AddSingleton<ILadderRung, ProjectVerifiersRung>();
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

        services.AddSingleton<ITaskStep, ImplementStep>();
        services.AddSingleton<ITaskStep, VerifyingStep>();
        services.AddSingleton<ITaskStep, ReviewingStep>();
        services.AddSingleton<ITaskStep, FixingStep>();
        services.AddSingleton<ITaskStep>(new PassThroughStep(TaskState.Gated, TaskState.Delivering, StepNote.Trusted("Policy gate", NotRun)));
        services.AddSingleton<TaskPipeline>();

        return services;
    }

    public static IServiceCollection AddCadeQueue(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<QueueOptions>()
            .Bind(configuration.GetSection(QueueOptions.SectionName))
            .Validate(options => options.Concurrency >= 1, AtLeastOne(nameof(QueueOptions.Concurrency)))
            .Validate(options => options.LeaseSeconds >= 1, AtLeastOne(nameof(QueueOptions.LeaseSeconds)))
            .Validate(options => options.RenewSeconds >= 1, AtLeastOne(nameof(QueueOptions.RenewSeconds)))
            .Validate(options => options.ReaperSeconds >= 1, AtLeastOne(nameof(QueueOptions.ReaperSeconds)))
            .Validate(options => options.PollSeconds >= 1, AtLeastOne(nameof(QueueOptions.PollSeconds)))
            .Validate(options => options.MergePollSeconds >= 1, AtLeastOne(nameof(QueueOptions.MergePollSeconds)))
            .Validate(
                options => options.RenewSeconds < options.LeaseSeconds,
                $"{QueueOptions.SectionName}:{nameof(QueueOptions.RenewSeconds)} must be below {nameof(QueueOptions.LeaseSeconds)}.")
            .ValidateOnStart();

        services.AddSingleton<QueueWorker>();
        services.AddSingleton<Reaper>();
        services.AddSingleton<StartupSweep>();
        services.AddSingleton<MergeObserver>();
        return services;
    }

    public static IServiceCollection AddCadeIntake(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IntakeOptions>()
            .Bind(configuration.GetSection(IntakeOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<IntakeOptions>, IntakeOptionsValidator>();
        services.AddSingleton<IssuePoller>();
        return services;
    }

    public static IServiceCollection AddMirrorLock(this IServiceCollection services) =>
        services.Decorate<IWorkspaceStore>(
            (provider, inner) => new MirrorLockedWorkspaceStore(inner, provider.GetRequiredService<IRepositoryLock>()));

    public static IServiceCollection AddRequiredSecret(this IServiceCollection services, SecretKey key) =>
        services.AddSingleton(new RequiredSecret(key));

    private static string AtLeastOne(string name) => $"{QueueOptions.SectionName}:{name} must be at least 1.";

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
