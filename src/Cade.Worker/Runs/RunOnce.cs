using System.Globalization;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Runs;
using Cade.Application.Agents;
using Cade.Application.Delivery;
using Cade.Application.Sandbox;
using Cade.Domain.Agents;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Worker.Agent;
using Cade.Worker.CommandLine;
using Cade.Worker.Config;
using Cade.Worker.Delivery;
using Cade.Worker.Git;
using LibGit2Sharp;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Runs;

public sealed class RunOnce(RunOnceContext context)
{
    private delegate RunRecord RecordFor(RunOutcome outcome, Uri? pullRequest = null, string? error = null);

    private sealed record Prepared(
        TaskSpec Task,
        SecretSet Secrets,
        RepositoryId Repository,
        BranchName BaseBranch,
        string ProjectInstructions,
        string PromptTemplate,
        HarnessSnapshot Snapshot,
        string ImageId);

    public async Task<RunRecord> ExecuteAsync(RunOnceRequest request, CancellationToken ct)
    {
        var secrets = context.SecretStore.Load();
        var task = TaskFile.Read(request.TaskFilePath);
        var repository = RepositoryId.Parse(request.Repo);
        var baseBranch = BranchName.Parse(request.BaseBranch);
        var projectInstructions = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "projects", repository.Name.ToLowerInvariant(), "CLAUDE.md"));
        var promptTemplate = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "prompts", "task.md"));
        var snapshot = HarnessSnapshot.Take(context.Paths.HarnessPath);
        var image = await context.Runtime.ResolveImageAsync(ImageReference.Parse(context.Options.Image), ct);

        return await RunAsync(
            new Prepared(task, secrets, repository, baseBranch, projectInstructions, promptTemplate, snapshot, image.Id), ct);
    }

    private async Task<RunRecord> RunAsync(Prepared p, CancellationToken ct)
    {
        var runId = RunId.For(p.Task.Id, context.Clock.GetUtcNow());
        var runDirectory = Path.Combine(context.Paths.Runs, runId.Value);
        var startedAt = context.Clock.GetUtcNow();
        var started = context.Clock.GetTimestamp();
        Workspace? workspace = null;
        AgentTelemetry? agent = null;

        RunRecord Record(RunOutcome outcome, Uri? pullRequest = null, string? error = null) => new(
            runId.Value, p.Task.Id.Value, p.Repository.ToString(), p.BaseBranch.Value, workspace?.BaseCommit ?? "",
            p.Snapshot.RepoCommit, p.Snapshot.RepoDirty, p.Snapshot.HarnessTree, p.Snapshot.HarnessDirty,
            agent?.Session?.CliVersion ?? ImageTag(context.Options.Image),
            agent?.Session?.Model ?? context.Options.Model,
            p.ImageId, context.Runtime.Name,
            agent?.Session?.SessionId, agent?.Finished?.Subtype, agent?.Finished?.IsError,
            agent?.Finished?.NumTurns, agent?.Finished?.TotalCostUsd, agent?.ToolCalls ?? 0,
            agent?.ExitCode, startedAt, context.Clock.GetElapsedTime(started),
            outcome, pullRequest, error);

        RunRecord record;
        try
        {
            Directory.CreateDirectory(runDirectory);
            var cloneUrl = string.Format(CultureInfo.InvariantCulture, context.Options.CloneUrlTemplate, p.Repository.ToString());
            var mirror = new RepoMirror(context.Paths.Mirrors).EnsureUpToDate(cloneUrl, p.Repository.ToString());
            workspace = Workspaces.Create(mirror, context.Paths.Workspaces, p.Task.Id.Value, p.BaseBranch.Value, runId.Value);
            var branch = AgentBranch.For(p.Task.Id);
            var prompt = PromptRenderer.Render(p.PromptTemplate, new Dictionary<string, string>
            {
                ["repo"] = p.Repository.ToString(),
                ["branch"] = branch.Value,
                ["project_instructions"] = p.ProjectInstructions,
                ["task"] = p.Task.Body
            });

            agent = await NewAgentRunner().RunAsync(
                new AgentRunRequest(
                    runId, prompt, WorkspaceLocation.Parse(workspace.Path), new HarnessLocation(context.Paths.HarnessPath),
                    p.Secrets, ImageReference.Parse(context.Options.Image)),
                ct);

            record = await DeliverAsync(p, workspace, agent, branch, cloneUrl, Record, ct);
        }
        catch (Exception exception)
        {
            record = Record(RunOutcome.OrchestratorError, error: p.Secrets.Redact(exception.Message));
        }

        record = HideKeptGit(workspace, record);
        RunRecordStore.Write(runDirectory, record);
        return record;
    }

    private static RunRecord HideKeptGit(Workspace? workspace, RunRecord record)
    {
        if (workspace is null
            || record.Outcome is RunOutcome.PullRequestOpened or RunOutcome.NoChanges
            || !Directory.Exists(workspace.Path))
        {
            return record;
        }

        try
        {
            Workspaces.HideAgentGit(workspace);
            return record;
        }
        catch (Exception exception)
        {
            var failure = $"could not hide the workspace git directory: {exception.Message}";
            var earlier = record.Error is { } error && error.EndsWith('.') ? error[..^1] : record.Error;
            return record with { Error = string.IsNullOrEmpty(earlier) ? failure : $"{earlier}. Also {failure}" };
        }
    }

    private async Task<RunRecord> DeliverAsync(
        Prepared p, Workspace workspace, AgentTelemetry agent, AgentBranch branch, string cloneUrl, RecordFor record, CancellationToken ct)
    {
        if (agent.Termination == Termination.TimedOut)
        {
            return record(RunOutcome.TimedOut);
        }

        if (!agent.FinishedCleanly)
        {
            return record(RunOutcome.AgentFailed);
        }

        var sha = WorkspaceCommitter.CommitAll(workspace, p.Task.Title.Value, context.AuthorFor(context.Clock.GetUtcNow()));
        if (sha is null)
        {
            Workspaces.Delete(workspace);
            return record(RunOutcome.NoChanges);
        }

        if (CommitSecretScan.Find(workspace, sha, SecretScanPolicy.NeedlesFor(p.Secrets)) is { } needle)
        {
            return record(RunOutcome.OrchestratorError, error: $"secret found in commit: {needle.Label}");
        }

        new BranchPusher((_, _, _) => new UsernamePasswordCredentials { Username = p.Repository.Owner, Password = p.Secrets.Get(GitHubSecretKeys.Token).Value })
            .Push(workspace, cloneUrl);

        var interim = record(RunOutcome.PullRequestOpened);
        var draft = new PullRequestDraft(
            p.Repository.Owner, p.Repository.Name, branch.Value, p.BaseBranch.Value, p.Task.Title.Value, PullRequestBody.Build(p.Task, interim));
        var pullRequest = await context.OpenerFor(p.Secrets.Get(GitHubSecretKeys.Token).Value).OpenOrReuseAsync(draft, ct);

        Workspaces.Delete(workspace);
        return record(RunOutcome.PullRequestOpened, pullRequest);
    }

    private AgentRunner NewAgentRunner() => new(
        new ClaudeCodeCli(),
        new FileRunOutputStore(new RunDirectoryLayout(context.Paths.Runs)),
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

    private static string ReadHarnessFile(string path) =>
        File.Exists(path)
            ? File.ReadAllText(path)
            : throw new InvalidOperationException($"Harness file '{path}' does not exist.");

    private static string ImageTag(string image)
    {
        var colon = image.LastIndexOf(':');
        return colon > image.LastIndexOf('/') ? image[(colon + 1)..] : image;
    }
}
