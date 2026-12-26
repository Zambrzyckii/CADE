using Cade.Adapters.Local.Harness.Policy;
using Cade.Adapters.Local.Harness.Sidecars;
using Cade.Adapters.Local.Harness.Verification;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Harness;

internal sealed class GitHarness(HarnessLayout layout) : IHarness
{
    public HarnessLocation Location => HarnessLocation.Parse(layout.Root);

    public HarnessVersion ReadVersion()
    {
        var fullPath = Path.GetFullPath(layout.Root);
        var gitDirectory = Repository.Discover(fullPath)
            ?? throw new InvalidInputException($"'{fullPath}' is not inside a git repository.");

        using var repo = new Repository(gitDirectory);
        var relative = Path.GetRelativePath(repo.Info.WorkingDirectory, fullPath).Replace(Path.DirectorySeparatorChar, '/');

        var tip = repo.Head.Tip
            ?? throw new InvalidInputException("The repository has no commits.");
        var harnessTree = tip[relative]?.Target.Sha
            ?? throw new InvalidInputException($"'{relative}' is not committed at HEAD.");

        var repositoryState = StateOf(repo.RetrieveStatus(new StatusOptions()).IsDirty);
        var harnessState = StateOf(repo.RetrieveStatus(new StatusOptions { PathSpec = [relative] }).IsDirty);

        var repository = new TreeVersion(CommitId.Parse(tip.Sha), repositoryState);
        var harness = new TreeVersion(CommitId.Parse(harnessTree), harnessState);

        return new HarnessVersion(repository, harness);
    }

    public PromptTemplate ReadPromptTemplate(PromptKind kind) => new(ReadFile(layout.PromptTemplateFile(kind)));

    public ProjectInstructions ReadProjectInstructions(RepositoryId repository) =>
        new(ReadFile(layout.ProjectInstructionsFile(repository)));

    public string ReadSkill(RepositoryId repository, RunKind kind)
    {
        var path = layout.SkillFile(repository, kind);
        return SkillText(path, ReadFile(path));
    }

    public string? FindSkill(RepositoryId repository, RunKind kind)
    {
        var path = layout.SkillFile(repository, kind);
        return ReadOptional(path) is { } text ? SkillText(path, text) : null;
    }

    public VerificationRules ReadVerification(RepositoryId repository)
    {
        var path = layout.VerificationFile(repository);
        return VerificationFileParser.Parse(layout.ProjectName(repository), path, ReadFile(path));
    }

    public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository)
    {
        var path = layout.SidecarsFile(repository);
        return ReadOptional(path) is { } json ? SidecarsFileParser.Parse(path, json) : [];
    }

    public ProjectName? ProjectOf(RepositoryId repository) => layout.ProjectOf(repository);

    public ProjectPolicy ReadPolicy(RepositoryId repository)
    {
        var path = layout.PolicyFile(repository);
        return PolicyFileParser.Parse(path, ReadFile(path));
    }

    private static WorkingTreeState StateOf(bool dirty) => dirty ? WorkingTreeState.Dirty : WorkingTreeState.Clean;

    private static string SkillText(string path, string text) =>
        string.IsNullOrWhiteSpace(text) ? throw ProjectFiles.Invalid(path, "it holds no text") : text;

    private static string ReadFile(string path) =>
        File.Exists(path)
            ? File.ReadAllText(path)
            : throw new InvalidInputException($"Harness file '{path}' does not exist.");

    private static string? ReadOptional(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
}
