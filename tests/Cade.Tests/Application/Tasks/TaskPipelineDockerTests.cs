using System.Runtime.Versioning;
using Cade.Application.Sandbox;
using Docker.DotNet;
using Docker.DotNet.Models;
using TaskState = Cade.Domain.Tasks.Lifecycle.TaskState;

namespace Cade.Tests.Application.Tasks;

[Trait("Category", "Docker")]
[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class TaskPipelineDockerTests
{
    [Fact]
    public async Task Fake_agent_in_docker_reaches_delivering()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InDocker().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-docker");

        var state = await fixture.Pipeline.RunAsync(claim, TestContext.Current.CancellationToken);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal(5, (await fixture.ActionsAsync()).Count);
        var run = PipelineFixture.RunIdOf("pipeline-docker");
        Assert.Equal(
            "true", await fixture.Scalar<string>("select result->'verification'->>'passed' from runs where kind = 'implement'"));
        Assert.Equal(
            run + "-verify-1",
            await fixture.Scalar<string>("select result->'verification'->>'verifierRun' from runs where kind = 'implement'"));
        Assert.Equal(
            "reviewed", await fixture.Scalar<string>("select outcome from runs where id = @id", new { id = run + "-review-1" }));
        using var docker = new DockerClientBuilder().Build();
        var filters = new Dictionary<string, IDictionary<string, bool>>
        {
            ["name"] = new Dictionary<string, bool> { [RunResources.Prefix + run] = true }
        };
        Assert.Empty(await docker.Containers.ListContainersAsync(
            new ContainersListParameters { All = true, Filters = filters }, TestContext.Current.CancellationToken));
        Assert.Empty(await docker.Networks.ListNetworksAsync(
            new NetworksListParameters { Filters = filters }, TestContext.Current.CancellationToken));
    }
}
