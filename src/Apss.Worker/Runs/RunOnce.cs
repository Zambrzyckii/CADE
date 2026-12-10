using System.Globalization;
using System.Text.RegularExpressions;
using Apss.Worker.Agent;
using Apss.Worker.Config;
using Apss.Worker.Delivery;
using Apss.Worker.Git;
using Apss.Worker.Tasks;
using LibGit2Sharp;

namespace Apss.Worker.Runs;

public sealed partial class RunOnce(RunOnceContext context)
{
    private const string TranscriptFile = "transcript.jsonl";
    private const string StderrFile = "stderr.log";
    private const string RuntimeName = "docker";

    private delegate RunRecord RecordFor(RunOutcome outcome, Uri? pullRequest = null, string? error = null);

    private sealed record Prepared(
        RunOnceRequest Request,
        TaskFile Task,
        Secrets Secrets,
        string Owner,
        string Name,
        string ProjectInstructions,
        string PromptTemplate,
        HarnessSnapshot Snapshot,
        string ImageId);

    public async Task<RunRecord> ExecuteAsync(RunOnceRequest request, CancellationToken ct)
    {
        var secrets = SecretsFile.Load(context.Paths.SecretsFile);
        var task = TaskFile.Load(request.TaskFilePath);
        var (owner, name) = SplitRepo(request.Repo);
        var projectInstructions = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "projects", name.ToLowerInvariant(), "CLAUDE.md"));
        var promptTemplate = ReadHarnessFile(Path.Combine(context.Paths.HarnessPath, "prompts", "task.md"));
        var snapshot = HarnessSnapshot.Take(context.Paths.HarnessPath);
        var imageId = await context.ImageIdOf(context.Options.Image, ct);

        return await RunAsync(
            new Prepared(request, task, secrets, owner, name, projectInstructions, promptTemplate, snapshot, imageId), ct);
    }

    private async Task<RunRecord> RunAsync(Prepared p, CancellationToken ct)
    {
        var runId = RunIds.Create(p.Task.Id, context.Clock);
        var runDirectory = Path.Combine(context.Paths.Runs, runId);
        var startedAt = context.Clock.GetUtcNow();
        var started = context.Clock.GetTimestamp();
        Workspace? workspace = null;
        AgentRunResult? agent = null;

        RunRecord Record(RunOutcome outcome, Uri? pullRequest = null, string? error = null) => new(
            runId, p.Task.Id, p.Request.Repo, p.Request.BaseBranch, workspace?.BaseCommit ?? "",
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
            var cloneUrl = string.Format(CultureInfo.InvariantCulture, context.Options.CloneUrlTemplate, p.Request.Repo);
            var mirror = new RepoMirror(context.Paths.Mirrors).EnsureUpToDate(cloneUrl, p.Request.Repo);
            workspace = Workspaces.Create(mirror, context.Paths.Workspaces, p.Task.Id, p.Request.BaseBranch, runId);
            var branch = AgentRefs.ForTask(p.Task.Id);
            var prompt = PromptRenderer.Render(p.PromptTemplate, new Dictionary<string, string>
            {
                ["repo"] = p.Request.Repo,
                ["branch"] = branch,
                ["project_instructions"] = p.ProjectInstructions,
                ["task"] = p.Task.Body
            });

            agent = await new AgentRunner(context.Runtime, AgentOptions(), context.Clock).RunAsync(
                new AgentRunRequest(
                    runId, prompt, workspace, p.Secrets.ClaudeOAuthToken,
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
        Prepared p, Workspace workspace, AgentRunResult agent, string branch, string cloneUrl, RecordFor record, CancellationToken ct)
    {
        if (agent.TimedOut)
        {
            return record(RunOutcome.TimedOut);
        }

        if (agent.ExitCode != 0 || agent.Finished is null || agent.Finished.IsError)
        {
            return record(RunOutcome.AgentFailed);
        }

        var sha = WorkspaceCommitter.CommitAll(workspace, p.Task.Title, context.AuthorFor(context.Clock.GetUtcNow()));
        if (sha is null)
        {
            Workspaces.Delete(workspace);
            return record(RunOutcome.NoChanges);
        }

        if (CommitSecretScan.Find(workspace, sha, p.Secrets) is { } secretName)
        {
            return record(RunOutcome.OrchestratorError, error: $"secret found in commit: {secretName}");
        }

        new BranchPusher((_, _, _) => new UsernamePasswordCredentials { Username = p.Owner, Password = p.Secrets.GitHubToken })
            .Push(workspace, cloneUrl);

        var interim = record(RunOutcome.PullRequestOpened);
        var draft = new PullRequestDraft(
            p.Owner, p.Name, branch, p.Request.BaseBranch, p.Task.Title, PullRequestBody.Build(p.Task, interim));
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

    private static (string Owner, string Name) SplitRepo(string repo)
    {
        var match = RepoPattern().Match(repo);
        return match.Success
            ? (match.Groups["owner"].Value, match.Groups["name"].Value)
            : throw new InvalidOperationException($"Repository '{repo}' must be written as <owner>/<name>.");
    }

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

    [GeneratedRegex(@"^(?<owner>[A-Za-z0-9-]+)/(?<name>(?!\.{1,2}$)[A-Za-z0-9_.-]+)$")]
    private static partial Regex RepoPattern();
}
