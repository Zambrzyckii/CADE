using System.Runtime.Versioning;
using Cade.Domain.Errors;

namespace Cade.Tests.Application;

[SupportedOSPlatform("linux")]
public sealed class RunPreparationTests
{
    private readonly SpyRuntime _runtime = new();

    [Fact]
    public async Task Invalid_secrets_fail_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .WithSecrets("CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\n");

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains("CADE_GITHUB_TOKEN", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Missing_project_harness_fails_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess().WithRuntime(_runtime).ForRepository("test/other");

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains(Path.Combine("projects", "other", "CLAUDE.md"), error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Missing_git_identity_fails_before_any_container_starts()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .GitIdentityIsMissing("git user.name and user.email must be set");

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains("user.name", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Invalid_verifiers_file_fails_before_the_run_exists()
    {
        await using var scenario = RunScenario.InProcess()
            .WithRuntime(_runtime)
            .WithHarnessFile(Path.Combine("projects", "sample", "verifiers.json"), "{ \"verifierz\": [] }");

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => scenario.RunTaskAsync(TestContext.Current.CancellationToken));

        Assert.Contains(Path.Combine("projects", "sample", "verifiers.json"), error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(scenario.RunsIsEmpty);
    }
}
