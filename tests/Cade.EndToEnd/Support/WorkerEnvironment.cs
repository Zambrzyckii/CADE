using System.Runtime.Versioning;

namespace Cade.EndToEnd.Support;

/// <summary>
/// Every variable of the program, which inherits nothing from the test run.
/// A setting that is missing here comes from the appsettings.json of the worker, so a mistake there fails the test.
/// </summary>
[SupportedOSPlatform("linux")]
internal static class WorkerEnvironment
{
    private const string DotnetRoot = "DOTNET_ROOT";
    private const string GitConfig = "[user]\n\tname = Owner\n\temail = owner@example.invalid\n";

    public static Dictionary<string, string> For(
        RunScenario scenario, PostgresTestDatabase database, Uri gitHub, TestCertificate certificate, TempDir home)
    {
        File.WriteAllText(Path.Combine(home.Path, ".gitconfig"), GitConfig);
        var noCertificates = Directory.CreateDirectory(Path.Combine(home.Path, "certificates")).FullName;
        var environment = new Dictionary<string, string>
        {
            ["HOME"] = home.Path,
            ["SSL_CERT_FILE"] = certificate.PemFile,
            ["SSL_CERT_DIR"] = noCertificates,
            ["Cade__Sandbox__Image"] = TestImages.FakeClaude,
            ["Cade__Storage__DataRoot"] = scenario.DataRoot,
            ["Cade__Storage__SecretsFile"] = scenario.SecretsFile,
            ["Cade__Storage__PostgresEnvFile"] = PostgresTestDatabase.PasswordFile,
            ["Cade__Harness__Path"] = scenario.HarnessPath,
            ["Cade__GitHub__ApiBaseUrl"] = gitHub.ToString(),
            ["Cade__GitHub__CloneUrlTemplate"] = CloneUrlTemplate(scenario, home),
            ["Cade__Postgres__ConnectionString"] = database.ConnectionString,
            ["Cade__Intake__Repositories__0__Repository"] = StandInRepository.FullName,
            ["Cade__Queue__PollSeconds"] = "1",
            ["Cade__Queue__MergePollSeconds"] = "1",
        };
        if (Environment.GetEnvironmentVariable(DotnetRoot) is { Length: > 0 } dotnet)
        {
            environment[DotnetRoot] = dotnet;
        }

        return environment;
    }

    // The template must name the repository, and the bare repository of the scenario has a random path, so a link leads there.
    private static string CloneUrlTemplate(RunScenario scenario, TempDir home)
    {
        var template = Path.Combine(home.Path, "clones", "{0}.git");
        var link = template.Replace("{0}", StandInRepository.FullName, StringComparison.Ordinal);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Directory.CreateSymbolicLink(link, scenario.Remote.Path);
        return template;
    }
}
