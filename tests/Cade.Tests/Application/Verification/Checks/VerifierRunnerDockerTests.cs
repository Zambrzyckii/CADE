using System.Runtime.Versioning;
using Cade.Application.Ports;
using Cade.Application.Verification.Checks;
using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Application.Verification.Checks;

[Trait("Category", "Docker")]
[SupportedOSPlatform("linux")]
public sealed class VerifierRunnerDockerTests : IAsyncLifetime
{
    private readonly DockerClient _docker = new DockerClientBuilder().Build();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        _docker.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Checks_run_against_a_fresh_checkout_of_the_commit()
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        await using var scenario = RunScenario.InDocker().WithHarnessFile(
            "projects/sample/verifiers.json", VerifiersJson("fresh", "test -f committed.txt && test ! -e uncommitted.txt"));
        var services = scenario.Services;
        var (head, commit) = await CommittedWorkspace.CreateAsync(
            services, "committed.txt", "committed\n", TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(head.Location.Value, "uncommitted.txt"), "uncommitted\n");
        var harness = services.GetRequiredService<IHarness>();

        var run = await services.GetRequiredService<VerifierRunner>().RunAsync(
            new VerifierRunRequest(
                SampleRun.Task(), head, commit, harness.ReadVerification(CommittedWorkspace.Repository), [], 1),
            TestContext.Current.CancellationToken);

        var check = Assert.Single(run.Checks);
        Assert.Equal("fresh", check.Name);
        Assert.Equal(CheckStatus.Passed, check.Status);
        Assert.Equal(0, check.ExitCode);
        Assert.Matches(@"^ok fresh \(\d+ s\)$", check.Output);
        Assert.Empty(await _docker.Containers.ListContainersAsync(
            new ContainersListParameters { All = true, Filters = NameFilter(run.Run.Value) },
            TestContext.Current.CancellationToken));
        Assert.Empty(await _docker.Networks.ListNetworksAsync(
            new NetworksListParameters { Filters = NameFilter(run.Run.Value) }, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(head.Location.Value)!, run.Run.Value)));
    }

    [Fact]
    public async Task Checks_reach_the_sidecar()
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude, TestImages.Postgres);
        await using var scenario = RunScenario.InDocker()
            .WithHarnessFile("projects/sample/verifiers.json", VerifiersJson("database", "exec 3<>/dev/tcp/postgres/5432"))
            .WithHarnessFile(
                "projects/sample/sidecars.json",
                File.ReadAllText(Path.Combine(RepositoryRoot.Path, "harness", "projects", "claushh", "sidecars.json")));
        var services = scenario.Services;
        var (head, commit) = await CommittedWorkspace.CreateAsync(
            services, "committed.txt", "committed\n", TestContext.Current.CancellationToken);
        var harness = services.GetRequiredService<IHarness>();

        var run = await services.GetRequiredService<VerifierRunner>().RunAsync(
            new VerifierRunRequest(
                SampleRun.Task(), head, commit, harness.ReadVerification(CommittedWorkspace.Repository),
                harness.ReadSidecars(CommittedWorkspace.Repository), 1),
            TestContext.Current.CancellationToken);

        Assert.Equal(CheckStatus.Passed, Assert.Single(run.Checks).Status);
    }

    private static string VerifiersJson(string name, string command) =>
        SampleRun.VerifiersJson.Replace(
            "{ \"name\": \"ok\", \"run\": \"true\", \"timeoutSeconds\": 60 }",
            $"{{ \"name\": \"{name}\", \"run\": \"{command}\", \"timeoutSeconds\": 60 }}",
            StringComparison.Ordinal);

    private static Dictionary<string, IDictionary<string, bool>> NameFilter(string run) =>
        new() { ["name"] = new Dictionary<string, bool> { ["cade-run-" + run] = true } };
}
