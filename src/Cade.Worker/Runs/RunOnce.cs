using System.Globalization;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Worker.Agent;
using Cade.Worker.CommandLine;
using Cade.Worker.Config;
using Cade.Worker.Delivery;
using Cade.Worker.Git;
using LibGit2Sharp;

namespace Cade.Worker.Runs;

public sealed class RunOnce(RunOnceContext context)
{
    private const string TranscriptFile = "transcript.jsonl";
    private const string StderrFile = "stderr.log";
    private const string RuntimeName = "docker";

    private delegate RunRecord RecordFor(RunOutcome outcome, Uri? pullRequest = null, string? error = null);

    private sealed record Prepared(
        TaskSpec Task,
        Secrets Secrets,
        RepositoryId Repository,
        BranchName BaseBranch,
        string ProjectInstructions,
        string PromptTemplate,
        HarnessSnapshot Snapshot,
        string ImageId);

    public async Task<RunRecord> ExecuteAsync(RunOnceRequest request, CancellationToken ct)
    {
        var secrets = SecretsFile.Load(context.Paths.SecretsFile);
        var task = TaskFile.Read(request.TaskFilePath);
        var repository = RepositoryId.Parse(request.Repo);
        var baseBranch = BranchName.Parse(request.BaseBranch);
        var projectInstructions = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "projects", repository.Name.ToLowerInvariant(), "CLAUDE.md"));
        var promptTemplate = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "prompts", "task.md"));
        var snapshot = HarnessSnapshot.Take(context.Paths.HarnessPath);
        var imageId = await context.ImageIdOf(context.Options.Image, ct);

        return await RunAsync(
            new Prepared(task, secrets, repository, baseBranch, projectInstructions, promptTemplate, snapshot, imageId), ct);
    }

    private async Task<RunRecord> RunAsync(Prepared p, CancellationToken ct)
    {
        var runId = RunId.For(p.Task.Id, context.Clock.GetUtcNow());
        var runDirectory = Path.Combine(context.Paths.Runs, runId.Value);
        var startedAt = context.Clock.GetUtcNow();
        var started = context.Clock.GetTimestamp();
        Workspace? workspace = null;
        AgentRunResult? agent = null;

        RunRecord Record(RunOutcome outcome, Uri? pullRequest = null, string? error = null) => new(
            runId.Value, p.Task.Id.Value, p.Repository.ToString(), p.BaseBranch.Value, workspace?.BaseCommit ?? "",
            p.Snapshot.RepoCommit, p.Snapshot.RepoDirty, p.Snapshot.HarnessTree, p.Snapshot.HarnessDirty,
            agent?.Session?.ClaudeCodeVersion ?? ImageTag(context.Options.Image),
            agent?.Session?.Model ?? context.Options.Model,
            p.ImageId, RuntimeName,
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

            agent = await new AgentRunner(context.Runtime, AgentOptions(), context.Clock).RunAsync(
                new AgentRunRequest(
                    runId.Value, prompt, workspace, p.Secrets.ClaudeOAuthToken,
                    Path.Combine(runDirectory, TranscriptFile), Path.Combine(runDirectory, StderrFile)),
                ct);

            record = await DeliverAsync(p, workspace, agent, branch, cloneUrl, Record, ct);
        }
        catch (Exception exception)
        {
            record = Record(RunOutcome.OrchestratorError, error: Redact(exception.Message, p.Secrets));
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
        Prepared p, Workspace workspace, AgentRunResult agent, AgentBranch branch, string cloneUrl, RecordFor record, CancellationToken ct)
    {
        if (agent.TimedOut)
        {
            return record(RunOutcome.TimedOut);
        }

        if (agent.ExitCode != 0 || agent.Finished is null || agent.Finished.IsError)
        {
            return record(RunOutcome.AgentFailed);
        }

        var sha = WorkspaceCommitter.CommitAll(workspace, p.Task.Title.Value, context.AuthorFor(context.Clock.GetUtcNow()));
        if (sha is null)
        {
            Workspaces.Delete(workspace);
            return record(RunOutcome.NoChanges);
        }

        if (CommitSecretScan.Find(workspace, sha, p.Secrets) is { } secretName)
        {
            return record(RunOutcome.OrchestratorError, error: $"secret found in commit: {secretName}");
        }

        new BranchPusher((_, _, _) => new UsernamePasswordCredentials { Username = p.Repository.Owner, Password = p.Secrets.GitHubToken })
            .Push(workspace, cloneUrl);

        var interim = record(RunOutcome.PullRequestOpened);
        var draft = new PullRequestDraft(
            p.Repository.Owner, p.Repository.Name, branch.Value, p.BaseBranch.Value, p.Task.Title.Value, PullRequestBody.Build(p.Task, interim));
        var pullRequest = await context.OpenerFor(p.Secrets.GitHubToken).OpenOrReuseAsync(draft, ct);

        Workspaces.Delete(workspace);
        return record(RunOutcome.PullRequestOpened, pullRequest);
    }

    private AgentRunnerOptions AgentOptions() => new(
        context.Options.Image,
        context.Options.Network,
        context.Options.ProxyUrl,
        context.Paths.HarnessPath,
        context.Options.Model,
        context.Options.MaxTurns,
        context.Options.MaxBudgetUsd,
        context.Options.MemoryBytes,
        context.Options.Cpus,
        TimeSpan.FromSeconds(context.Options.TimeoutSeconds));

    private static string ReadHarnessFile(string path) =>
        File.Exists(path)
            ? File.ReadAllText(path)
            : throw new InvalidOperationException($"Harness file '{path}' does not exist.");

    private static string ImageTag(string image)
    {
        var colon = image.LastIndexOf(':');
        return colon > image.LastIndexOf('/') ? image[(colon + 1)..] : image;
    }

    private static string Redact(string message, Secrets secrets) =>
        message
            .Replace(secrets.ClaudeOAuthToken, "***", StringComparison.Ordinal)
            .Replace(secrets.GitHubToken, "***", StringComparison.Ordinal);
}
