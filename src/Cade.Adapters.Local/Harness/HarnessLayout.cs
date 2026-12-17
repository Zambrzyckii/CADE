using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessLayout(string root, ProjectRouter router)
{
    public static string ResolvePath(HarnessOptions options, string currentDirectory) =>
        Path.GetFullPath(options.Path, currentDirectory);

    public string Root { get; } = root;

    public string PromptTemplateFile(RunKind kind) => Path.Combine(Root, "prompts", kind switch
    {
        RunKind.Implement => "task.md",
        RunKind.Fix => "fix.md",
        RunKind.Review => "review.md",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind.")
    });

    public string ContinuationTemplateFile => Path.Combine(Root, "prompts", "continue.md");

    public string ProjectInstructionsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "CLAUDE.md");

    public string ReviewSkillFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "review-skill.md");

    public string? ProjectOf(RepositoryId repository) => router.ProjectOf(repository);

    public string ProjectName(RepositoryId repository) =>
        ProjectOf(repository)
        ?? throw new InvalidInputException($"Repository '{repository}' has no project in harness/{ProjectRouter.FileName}.");

    public string PolicyFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "policy.json");

    public string VerificationFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "verifiers.json");

    public string SidecarsFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "sidecars.json");
}
