using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal sealed class GitWorkspaceStore(StorageLayout layout) : IWorkspaceStore
{
    public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) =>
        Task.Run(() => GitCall.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            layout.EnsureDataRoot();
            var mirror = new RepositoryMirror(layout).Fetch(request.CloneUrl, request.Repository, ct);
            ct.ThrowIfCancellationRequested();
            var folder = layout.WorkspaceFor(request.Run);
            var workspace = (request.Start, request.PullRequest) switch
            {
                ({ } start, _) => WorkspaceCloner.CloneCommit(
                    layout.GitDirFor(start.Source.Location), folder, start.Source.Branch, request.Branch, start.Commit, ct),
                (_, { } pullRequest) => WorkspaceCloner.ClonePullRequest(mirror, folder, request.Branch, pullRequest.LastPushed, ct),
                _ => WorkspaceCloner.Clone(mirror, folder, request.BaseBranch, request.Branch, ct),
            };
            var branchSource = request.Start is { } earlier
                ? new OwnedGitDirectory.BranchSource(layout.GitDirFor(earlier.Source.Location), earlier.Source.Branch)
                : request.PullRequest is null ? null : new OwnedGitDirectory.BranchSource(mirror, request.Branch);
            OwnedGitDirectory.Create(layout, workspace, mirror, request.BaseBranch, branchSource);
            return workspace;
        }, ct));

    public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
        Task.Run(() => GitCall.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            layout.EnsureDataRoot();
            return WorkspaceCloner.CloneCommit(
                layout.GitDirFor(source.Location), layout.WorkspaceFor(run), source.Branch, source.Branch, commit, ct);
        }, ct));

    public ArchiveResult Archive(Workspace workspace) => WorkspaceArchiver.Archive(layout, workspace.Location);

    public void DeleteWorkspace(Workspace workspace)
    {
        var path = workspace.Location.Value;
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public void DeleteGitDirectory(Workspace workspace) => DeleteGitDirectory(layout.GitDirFor(workspace.Location));

    public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep)
    {
        var archived = 0;
        var failures = new List<string>();
        if (Directory.Exists(layout.Workspaces))
        {
            foreach (var folder in Directory.GetDirectories(layout.Workspaces))
            {
                try
                {
                    var archiveResult = WorkspaceArchiver.Archive(layout, WorkspaceLocation.Parse(folder));
                    switch (archiveResult)
                    {
                        case ArchiveResult.Archived:
                            archived++;
                            break;
                        case ArchiveResult.NotArchived notArchived:
                            failures.Add($"{folder}: {notArchived.Failure}");
                            break;
                        default:
                            throw new InvalidOperationException($"Unknown archive result {archiveResult.GetType().Name}.");
                    }
                }
                catch (Exception exception)
                {
                    failures.Add($"{folder}: {exception.Message}");
                }
            }
        }

        var kept = keep.Select(layout.GitDirFor).ToHashSet(StringComparer.Ordinal);
        var removed = 0;
        if (Directory.Exists(layout.GitDirs))
        {
            foreach (var gitDirectory in Directory.GetDirectories(layout.GitDirs).Where(path => !kept.Contains(path)))
            {
                try
                {
                    DeleteGitDirectory(gitDirectory);
                    removed++;
                }
                catch (Exception exception)
                {
                    failures.Add($"{gitDirectory}: {exception.Message}");
                }
            }
        }

        return new SweepReport(archived, removed, failures);
    }

    private static void DeleteGitDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
