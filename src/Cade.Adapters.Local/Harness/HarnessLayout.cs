using Cade.Application.Prompts;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Adapters.Local.Harness;

internal sealed class HarnessLayout(string root, ProjectRouter router)
{
    public static string ResolvePath(HarnessOptions options, string currentDirectory) =>
        Path.GetFullPath(options.Path, currentDirectory);

    public string Root { get; } = root;

    public string PromptTemplateFile(PromptKind kind) => Path.Combine(Root, "prompts", kind switch
    {
        PromptKind.Implement => "task.md",
        PromptKind.Fix => "fix.md",
        PromptKind.Continue => "continue.md",
        PromptKind.Review => "review.md",
        PromptKind.Plan => "plan.md",
        PromptKind.Sweep => "sweep.md",
        PromptKind.Triage => "triage.md",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown prompt kind.")
    });

    public string ProjectInstructionsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "CLAUDE.md");

    public string SkillFile(RepositoryId repository, RunKind kind) =>
        Path.Combine(Root, "projects", ProjectName(repository), $"{RunKindNames.Name(kind)}-skill.md");

    public ProjectName? ProjectOf(RepositoryId repository) => router.ProjectOf(repository);

    public string ProjectName(RepositoryId repository) =>
        ProjectOf(repository)?.Value
        ?? throw new InvalidInputException($"Repository '{repository}' has no project in harness/{ProjectRouter.FileName}.");

    public string PolicyFile(RepositoryId repository) => Path.Combine(Root, "projects", ProjectName(repository), "policy.json");

    public string VerificationFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "verifiers.json");

    public string SidecarsFile(RepositoryId repository) =>
        Path.Combine(Root, "projects", ProjectName(repository), "sidecars.json");
}
