using Cade.Adapters.Docker;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerSidecarFactoryTests
{
    private static readonly RunId Run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    [Fact]
    public void Sidecar_has_its_alias_limits_labels_tmpfs_and_healthcheck()
    {
        var parameters = DockerSidecarFactory.Create(Spec());

        Assert.Equal("cade-run-" + Run.Value + "-sidecar-postgres", parameters.Name);
        Assert.Equal("postgres:17.11", parameters.Image);
        Assert.Equal(
            new Dictionary<string, string> { ["cade.run-id"] = Run.Value, ["cade.role"] = "sidecar" }, parameters.Labels);
        Assert.NotNull(parameters.Healthcheck);
        Assert.Equal(["CMD", "pg_isready", "-h", "127.0.0.1"], parameters.Healthcheck.Test);
        Assert.Equal(TimeSpan.FromSeconds(1), parameters.Healthcheck.Interval);
        Assert.Equal(TimeSpan.FromSeconds(5), parameters.Healthcheck.Timeout);
        Assert.Equal(60, parameters.Healthcheck.Retries);
        Assert.NotNull(parameters.HostConfig);
        Assert.Equal("cade-run-" + Run.Value, parameters.HostConfig.NetworkMode);
        Assert.Equal(536870912, parameters.HostConfig.Memory);
        Assert.Equal(536870912, parameters.HostConfig.MemorySwap);
        Assert.Equal(1_500_000_000, parameters.HostConfig.NanoCPUs);
        Assert.True(parameters.HostConfig.Init);
        Assert.Equal(new Dictionary<string, string> { ["/var/lib/postgresql/data"] = "" }, parameters.HostConfig.Tmpfs);
        Assert.NotNull(parameters.NetworkingConfig);
        var endpoint = Assert.Single(parameters.NetworkingConfig.EndpointsConfig);
        Assert.Equal("cade-run-" + Run.Value, endpoint.Key);
        Assert.Equal(["postgres"], endpoint.Value.Aliases);
    }

    [Fact]
    public void Sidecar_gets_no_proxy_variables()
    {
        var parameters = DockerSidecarFactory.Create(Spec());

        Assert.NotNull(parameters.Env);
        Assert.Equal(["POSTGRES_PASSWORD=secret", "POSTGRES_USER=claushh"], parameters.Env.Order());
    }

    private static SidecarSpec Spec() =>
        new(
            SandboxName.ForSidecar(Run, "postgres"),
            Run,
            RunNetworkName.For(Run),
            "postgres",
            ImageReference.Parse("postgres:17.11"),
            new Dictionary<string, string> { ["POSTGRES_USER"] = "claushh", ["POSTGRES_PASSWORD"] = "secret" },
            ["pg_isready", "-h", "127.0.0.1"],
            ["/var/lib/postgresql/data"],
            new ResourceLimits(536870912, 1.5));
}
