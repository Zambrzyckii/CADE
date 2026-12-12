using Cade.Domain.Errors;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed class VerifiedWorkspaceRepository : IDisposable
{
    private VerifiedWorkspaceRepository(Repository repository) => Repository = repository;

    public Repository Repository { get; }

    public static VerifiedWorkspaceRepository Open(Workspace workspace)
    {
        var root = Path.GetFullPath(workspace.Location.Value);
        WorkspaceGitVerifier.Verify(root);

        var repository = new Repository(root);
        var expectedGitPath = new DirectoryInfo(Path.Combine(root, ".git")).FullName + Path.DirectorySeparatorChar;
        var expectedWorkingDirectory = root + Path.DirectorySeparatorChar;
        if (repository.Info.Path != expectedGitPath || repository.Info.WorkingDirectory != expectedWorkingDirectory)
        {
            repository.Dispose();
            throw new UntrustedWorkspaceException("The workspace repository does not resolve to its own directory.");
        }

        return new VerifiedWorkspaceRepository(repository);
    }

    public void Dispose() => Repository.Dispose();
}
