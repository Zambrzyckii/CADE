namespace Cade.Tests.Architecture;

internal static class ProjectRules
{
    public static IReadOnlyList<string> Abstractions { get; } =
    [
        "Microsoft.Extensions.Configuration.Abstractions",
        "Microsoft.Extensions.Configuration.Binder",
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Logging.Abstractions",
        "Microsoft.Extensions.Options",
        "Microsoft.Extensions.Options.ConfigurationExtensions",
        "Microsoft.Extensions.Primitives",
    ];

    public static IReadOnlyList<string> WorkerTransitional { get; } =
    [
        "Docker.DotNet",
        "LibGit2Sharp",
        "Octokit",
    ];

    public static IReadOnlyList<ProjectRule> All { get; } =
    [
        new("Cade.Domain", [], [], []),
        new("Cade.Application",
            ["Cade.Domain"],
            ["Microsoft.Extensions.Logging.Abstractions", "Microsoft.Extensions.Options.ConfigurationExtensions"],
            ["Cade.Domain", .. Abstractions]),
        new("Cade.Adapters.ClaudeCode",
            ["Cade.Application"],
            [],
            ["Cade.Domain", "Cade.Application", .. Abstractions]),
        new("Cade.Adapters.Docker",
            ["Cade.Application"],
            ["Docker.DotNet.Enhanced"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "Docker.DotNet"]),
        new("Cade.Adapters.Local",
            ["Cade.Application"],
            ["LibGit2Sharp"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "LibGit2Sharp"]),
        new("Cade.Adapters.GitHub",
            ["Cade.Application"],
            ["Octokit"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "Octokit"]),
        new("Cade.Worker",
            [
                "Cade.Application",
                "Cade.Adapters.ClaudeCode",
                "Cade.Adapters.Docker",
                "Cade.Adapters.Local",
                "Cade.Adapters.GitHub",
            ],
            ["Microsoft.Extensions.Hosting"],
            [
                "Cade.Domain",
                "Cade.Application",
                "Cade.Adapters.ClaudeCode",
                "Cade.Adapters.Docker",
                "Cade.Adapters.Local",
                "Cade.Adapters.GitHub",
                "Microsoft.Extensions",
                .. WorkerTransitional,
            ]),
    ];

    public static bool Allows(string allowed, string assembly) =>
        assembly == allowed || assembly.StartsWith(allowed + ".", StringComparison.Ordinal);
}
