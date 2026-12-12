using Cade.Domain.Repositories;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessLayout(string root)
{
    public string Root { get; } = root;

    public string PromptTemplateFile => Path.Combine(Root, "prompts", "task.md");

    public string ProjectInstructionsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", repository.Name.ToLowerInvariant(), "CLAUDE.md");
}
