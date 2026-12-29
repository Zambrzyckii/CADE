using Cade.Adapters.Docker;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerContainerFactoryTests
{
    private static readonly RunId Run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    private static readonly DockerSandboxOptions Options = new() { ProxyUrl = "http://cade-proxy:3128" };

    [Fact]
    public void Sandbox_without_a_workspace_mounts_no_workspace()
    {
        var parameters = DockerContainerFactory.Create(
            Spec(harness: HarnessLocation.Parse("/srv/harness"), withWorkspace: false), Options);

        Assert.NotNull(parameters.HostConfig);
        Assert.Equal(["/srv/harness:/harness:ro"], parameters.HostConfig.Binds);
    }

    [Fact]
    public void Adds_the_proxy_variables_to_the_command_environment()
    {
        var parameters = DockerContainerFactory.Create(
            Spec(environment: new Dictionary<string, string> { ["CLAUDE_CODE_OAUTH_TOKEN"] = "test-claude-token" }), Options);

        Assert.NotNull(parameters.Env);
        Assert.Equal(
            new HashSet<string>
            {
                "CLAUDE_CODE_OAUTH_TOKEN=test-claude-token",
                "HTTPS_PROXY=http://cade-proxy:3128",
                "HTTP_PROXY=http://cade-proxy:3128",
                "https_proxy=http://cade-proxy:3128",
                "http_proxy=http://cade-proxy:3128",
                "NO_PROXY=localhost,127.0.0.1",
                "no_proxy=localhost,127.0.0.1"
            },
            parameters.Env.ToHashSet());
        Assert.Equal(7, parameters.Env.Count);
    }

    [Fact]
    public void Proxy_variables_win_over_the_command_environment()
    {
        var parameters = DockerContainerFactory.Create(
            Spec(environment: new Dictionary<string, string>
            {
                ["HTTPS_PROXY"] = "http://elsewhere:1",
                ["NO_PROXY"] = ""
            }),
            Options);

        Assert.NotNull(parameters.Env);
        Assert.Single(parameters.Env, e => e.StartsWith("HTTPS_PROXY=", StringComparison.Ordinal));
        Assert.Contains("HTTPS_PROXY=http://cade-proxy:3128", parameters.Env);
        Assert.Contains("NO_PROXY=localhost,127.0.0.1", parameters.Env);
        Assert.DoesNotContain("HTTPS_PROXY=http://elsewhere:1", parameters.Env);
    }

    [Fact]
    public void Verifier_container_is_labelled_as_a_verifier()
    {
        var parameters = DockerContainerFactory.Create(Spec(role: SandboxRole.Verifier), Options);

        Assert.NotNull(parameters.Labels);
        Assert.Equal("verifier", parameters.Labels["cade.role"]);
        Assert.Equal(Run.Value, parameters.Labels["cade.run-id"]);
    }

    private static SandboxSpec Spec(
        HarnessLocation? harness = null,
        IReadOnlyDictionary<string, string>? environment = null,
        SandboxRole role = SandboxRole.Agent,
        bool withWorkspace = true) =>
        new(
            SandboxName.For(Run),
            Run,
            ImageReference.Parse("alpine:3.25.0"),
            new SandboxCommand(["true"], environment ?? new Dictionary<string, string>()),
            withWorkspace ? WorkspaceLocation.Parse("/data/ws") : null,
            harness,
            new ResourceLimits(536870912, 1.5),
            RunNetworkName.For(Run),
            role);
}
