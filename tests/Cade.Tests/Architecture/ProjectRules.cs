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
        new("Cade.Adapters.Postgres",
            ["Cade.Application"],
            ["Npgsql", "Dapper"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "Npgsql", "Dapper"]),
        new("Cade.Adapters.OpenTelemetry",
            ["Cade.Application"],
            ["OpenTelemetry.Extensions.Hosting", "OpenTelemetry.Exporter.OpenTelemetryProtocol"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "OpenTelemetry"]),
        new("Cade.Adapters.Kafka",
            ["Cade.Application"],
            ["Confluent.Kafka"],
            ["Cade.Domain", "Cade.Application", .. Abstractions, "Confluent.Kafka"]),
        new("Cade.Worker",
            [
                "Cade.Application",
                "Cade.Adapters.ClaudeCode",
                "Cade.Adapters.Docker",
                "Cade.Adapters.Local",
                "Cade.Adapters.GitHub",
                "Cade.Adapters.Postgres",
                "Cade.Adapters.OpenTelemetry",
                "Cade.Adapters.Kafka",
            ],
            ["Microsoft.Extensions.Hosting"],
            [
                "Cade.Domain",
                "Cade.Application",
                "Cade.Adapters.ClaudeCode",
                "Cade.Adapters.Docker",
                "Cade.Adapters.Local",
                "Cade.Adapters.GitHub",
                "Cade.Adapters.Postgres",
                "Cade.Adapters.OpenTelemetry",
                "Cade.Adapters.Kafka",
                "Microsoft.Extensions",
            ]),
        new("Cade.Panel",
            [
                "Cade.Application",
                "Cade.Adapters.Kafka",
                "Cade.Adapters.Postgres",
                "Cade.Adapters.Local",
            ],
            [],
            [
                "Cade.Domain",
                "Cade.Application",
                "Cade.Adapters.Kafka",
                "Cade.Adapters.Postgres",
                "Cade.Adapters.Local",
                "Microsoft.AspNetCore",
                "Microsoft.Extensions",
                "Microsoft.Net.Http.Headers",
            ]),
    ];

    public static bool Allows(string allowed, string assembly) =>
        assembly == allowed || assembly.StartsWith(allowed + ".", StringComparison.Ordinal);
}
