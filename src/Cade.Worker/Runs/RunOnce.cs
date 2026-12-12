using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Local.Runs;
using Cade.Application.Agents;
using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Application.Workspaces;
using Cade.Domain.Agents;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Worker.CommandLine;
using Cade.Worker.Config;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Runs;

internal sealed class RunOnce(RunOnceContext context)
{
    private delegate RunRecord RecordFor(RunOutcome outcome, Uri? pullRequest = null, string? error = null);

    private sealed record Prepared(
        TaskSpec Task,
        SecretSet Secrets,
        RepositoryId Repository,
        BranchName BaseBranch,
        ProjectInstructions ProjectInstructions,
        PromptTemplate PromptTemplate,
        HarnessVersion Version,
        string ImageId);

    public async Task<(RunRecord Record, string RecordLocation)> ExecuteAsync(RunOnceRequest request, CancellationToken ct)
    {
        var secrets = context.SecretStore.Load();
        var task = TaskFile.Read(request.TaskFilePath);
        var repository = RepositoryId.Parse(request.Repo);
        var baseBranch = BranchName.Parse(request.BaseBranch);
        var projectInstructions = context.Harness.ReadProjectInstructions(repository);
        var promptTemplate = context.Harness.ReadPromptTemplate();
        var version = context.Harness.ReadVersion();
        var image = await context.Runtime.ResolveImageAsync(ImageReference.Parse(context.Options.Image), ct);

        return await RunAsync(
            new Prepared(task, secrets, repository, baseBranch, projectInstructions, promptTemplate, version, image.Id), ct);
    }

    private async Task<(RunRecord Record, string RecordLocation)> RunAsync(Prepared p, CancellationToken ct)
    {
        var runId = RunId.For(p.Task.Id, context.Clock.GetUtcNow());
        var runDirectory = Path.Combine(context.Layout.Runs, runId.Value);
        var cli = new ClaudeCodeCli();
        var startedAt = context.Clock.GetUtcNow();
        var started = context.Clock.GetTimestamp();
        Workspace? workspace = null;
        AgentTelemetry? agent = null;

        RunRecord Record(RunOutcome outcome, Uri? pullRequest = null, string? error = null) => new(
            new RunIdentity(runId, p.Task.Id, p.Repository, p.BaseBranch, workspace?.BaseCommit),
            new RunProvenance(
                p.Version, p.ImageId, context.Runtime.Name,
                new AgentVersion(cli.Name, agent?.Session?.CliVersion ?? ImageTag(context.Options.Image)),
                agent?.Session?.Model ?? context.Options.Model),
            agent,
            new RunResult(
                outcome, pullRequest, error is null ? [] : [error], startedAt, context.Clock.GetElapsedTime(started)));

        RunRecord record;
        try
        {
            Directory.CreateDirectory(runDirectory);
            var branch = AgentBranch.For(p.Task.Id);
            workspace = await context.WorkspaceStore.CreateAsync(
                new WorkspaceRequest(runId, p.Repository, context.RepositoryHost.CloneUrl(p.Repository), p.BaseBranch, branch), ct);
            var prompt = p.PromptTemplate.Render(new TaskPrompt(p.Repository, branch, p.ProjectInstructions, p.Task));

            agent = await NewAgentRunner(cli).RunAsync(
                new AgentRunRequest(
                    runId, prompt, workspace.Location, context.Harness.Location,
                    p.Secrets, ImageReference.Parse(context.Options.Image)),
                ct);

            record = await DeliverAsync(p, workspace, agent, branch, Record, ct);
        }
        catch (Exception exception)
        {
            record = Record(RunOutcome.OrchestratorError, error: p.Secrets.Redact(exception.Message));
        }

        record = RetainKeptWorkspace(workspace, record);
        // A cancelled run must still leave its record.
        var location = await context.Records.SaveAsync(record, CancellationToken.None);
        return (record, location);
    }

    private RunRecord RetainKeptWorkspace(Workspace? workspace, RunRecord record)
    {
        if (workspace is null || !record.Result.Outcome.KeepsWorkspace)
        {
            return record;
        }

        if (context.WorkspaceStore.Retain(workspace).HideFailure is not { } message)
        {
            return record;
        }

        var failure = $"could not hide the workspace git directory: {message}";
        return record with { Result = record.Result with { Errors = [.. record.Result.Errors, failure] } };
    }

    private async Task<RunRecord> DeliverAsync(
        Prepared p, Workspace workspace, AgentTelemetry agent, AgentBranch branch, RecordFor record, CancellationToken ct)
    {
        if (agent.Termination == Termination.TimedOut)
        {
            return record(RunOutcome.TimedOut);
        }

        if (!agent.FinishedCleanly)
        {
            return record(RunOutcome.AgentFailed);
        }

        var commit = context.Git.CommitChanges(workspace, p.Task.Title, context.Authors.Read(), context.Clock.GetUtcNow());
        if (commit is null)
        {
            context.WorkspaceStore.Discard(workspace);
            return record(RunOutcome.NoChanges);
        }

        if (context.Git.FindSecret(workspace, commit, SecretScanPolicy.NeedlesFor(p.Secrets)) is { } needle)
        {
            return record(RunOutcome.OrchestratorError, error: $"secret found in commit: {needle.Label}");
        }

        await context.Git.PushBranchAsync(workspace, context.RepositoryHost.PushTarget(p.Repository, p.Secrets), ct);

        var interim = record(RunOutcome.PullRequestOpened);
        var body = PullRequestBody.Build(p.Task, interim.Identity, interim.Provenance, agent);
        var draft = new PullRequestDraft(p.Repository, branch, p.BaseBranch, p.Task.Title, body);
        var pullRequest = await context.RepositoryHost.FindOpenPullRequestAsync(draft, p.Secrets, ct)
            ?? await context.RepositoryHost.CreatePullRequestAsync(draft, p.Secrets, ct);

        context.WorkspaceStore.Discard(workspace);
        return record(RunOutcome.PullRequestOpened, pullRequest);
    }

    private AgentRunner NewAgentRunner(IAgentCli cli) => new(
        cli,
        new FileRunOutputStore(new RunDirectoryLayout(context.Layout.Runs)),
        new SandboxSession(context.Runtime, context.Clock),
        Options.Create(new AgentOptions
        {
            Model = context.Options.Model,
            MaxTurns = context.Options.MaxTurns,
            MaxBudgetUsd = context.Options.MaxBudgetUsd,
            TimeoutSeconds = context.Options.TimeoutSeconds
        }),
        Options.Create(new SandboxOptions
        {
            Image = context.Options.Image,
            MemoryBytes = context.Options.MemoryBytes,
            Cpus = context.Options.Cpus
        }));

    private static string ImageTag(string image)
    {
        var colon = image.LastIndexOf(':');
        return colon > image.LastIndexOf('/') ? image[(colon + 1)..] : image;
    }
}
