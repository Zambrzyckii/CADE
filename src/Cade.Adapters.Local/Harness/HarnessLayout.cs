using Cade.Domain.Repositories;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessLayout(string root)
{
    public string Root { get; } = root;

    public string PromptTemplateFile => Path.Combine(Root, "prompts", "task.md");

    public string ProjectInstructionsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "CLAUDE.md");

    public static string ProjectName(RepositoryId repository) => repository.Name.ToLowerInvariant();

    public string VerificationFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "verifiers.json");

    public string SidecarsFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "sidecars.json");
}
