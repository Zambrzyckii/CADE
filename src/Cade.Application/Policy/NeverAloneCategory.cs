namespace Cade.Application.Policy;

public static class NeverAloneCategory
{
    public const string WorkflowsOrCi = "workflows-or-ci";
    public const string Dependencies = "dependencies";
    public const string Migrations = "migrations";
    public const string AuthOrSecrets = "auth-or-secrets";
    public const string DeletedFilesOrPublicApi = "deleted-files-or-public-api";
    public const string WeakenedTests = "weakened-tests";
    public const string Specification = "specification";
    public const string Harness = "harness";

    public static IReadOnlyList<string> All { get; } =
    [
        WorkflowsOrCi, Dependencies, Migrations, AuthOrSecrets, DeletedFilesOrPublicApi, WeakenedTests, Specification, Harness
    ];

    public static IReadOnlyList<string> Configurable { get; } =
        [.. All.Where(name => name is not (WeakenedTests or Specification))];
}
