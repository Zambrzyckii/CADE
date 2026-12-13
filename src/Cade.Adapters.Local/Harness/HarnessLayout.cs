using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessLayout(string root)
{
    public string Root { get; } = root;

    public string PromptTemplateFile(RunKind kind) => Path.Combine(Root, "prompts", kind switch
    {
        RunKind.Implement => "task.md",
        RunKind.Fix => "fix.md",
        RunKind.Review => "review.md",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind.")
    });

    public string ProjectInstructionsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "CLAUDE.md");

    public string ReviewSkillFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "review-skill.md");

    public static string ProjectName(RepositoryId repository) => repository.Name.ToLowerInvariant();

    public string VerificationFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "verifiers.json");

    public string SidecarsFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "sidecars.json");
}
