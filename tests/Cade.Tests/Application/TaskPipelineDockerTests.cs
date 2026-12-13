using System.Runtime.Versioning;
using Cade.Application.Sandbox;
using Cade.Domain.Tasks;
using Docker.DotNet;

namespace Cade.Tests.Application;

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
        Assert.Equal(2, (await fixture.ActionsAsync()).Count);
        using var docker = new DockerClientBuilder().Build();
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync(
                SandboxName.Prefix + PipelineFixture.RunIdOf("pipeline-docker"), TestContext.Current.CancellationToken));
    }
}
