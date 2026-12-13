using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Application.Ports;
using Cade.Application.Workspaces;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal sealed class GitWorkspaceStore(StorageLayout layout) : IWorkspaceStore
{
    public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) =>
        Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            layout.EnsureDataRoot();
            var mirror = new RepositoryMirror(layout).EnsureUpToDate(request.Remote, request.Repository, ct);
            ct.ThrowIfCancellationRequested();
            var workspace = WorkspaceCloner.Clone(mirror, layout.WorkspaceFor(request.Run), request.Base, request.Branch, ct);
            OwnedGitDirectory.Create(layout, workspace, mirror, request.Base);
            return workspace;
        });

    public RetainedWorkspace Retain(Workspace workspace) => WorkspaceArchive.Retain(layout, workspace.Location);

    public void Discard(Workspace workspace)
    {
        var path = workspace.Location.Value;
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public void Release(Workspace workspace) => DeleteGitDirectory(layout.GitDirFor(workspace.Location));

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
                    var retained = WorkspaceArchive.Retain(layout, WorkspaceLocation.Parse(folder));
                    if (retained.Archive is not null)
                    {
                        archived++;
                    }
                    else
                    {
                        failures.Add($"{folder}: {retained.Failure}");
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
