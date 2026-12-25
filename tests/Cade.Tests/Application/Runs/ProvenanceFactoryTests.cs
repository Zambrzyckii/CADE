using Cade.Adapters.ClaudeCode;
using Cade.Application.Agents;
using Cade.Application.Runs;
using Cade.Domain.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Runs;

public sealed class ProvenanceFactoryTests
{
    private readonly ProvenanceFactory _factory = new(
        new ClaudeCodeCli(),
        new SpyRuntime(),
        new ServiceCollection()
            .Configure<AgentProfileOptions>(AgentProfileOptions.AgentSectionName, options => options.Model = "configured-model")
            .Configure<AgentProfileOptions>(AgentProfileOptions.ReviewSectionName, options => options.Model = "review-model")
            .BuildServiceProvider()
            .GetRequiredService<IOptionsMonitor<AgentProfileOptions>>(),
        [
            new StubRunKind(RunKind.Implement, []),
            new StubRunKind(RunKind.Fix, []),
            new StubRunKind(RunKind.Review, [], AgentProfileOptions.ReviewSectionName),
        ]);

    [Fact]
    public void Agent_version_comes_from_the_session()
    {
        var provenance = _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), SampleRun.Agent(), SampleRun.Request());

        Assert.Equal("Claude Code", provenance.AgentVersion.CliName);
        Assert.Equal("2.1.340", provenance.AgentVersion.Version);
        Assert.Equal("sha256:abc", provenance.ImageId);
        Assert.Equal("spy", provenance.Runtime);
        Assert.Equal(SampleRun.Provenance().HarnessVersion, provenance.HarnessVersion);
    }

    [Fact]
    public void Agent_version_falls_back_to_the_image_tag()
    {
        var withoutSession = SampleRun.Agent() with { Session = null };

        Assert.Equal(
            "9.9.9", _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), null, SampleRun.Request()).AgentVersion.Version);
        Assert.Equal(
            "9.9.9",
            _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), withoutSession, SampleRun.Request()).AgentVersion.Version);
    }

    [Fact]
    public void Agent_version_without_a_tag_is_the_image_reference()
    {
        var provenance = _factory.For(SampleRun.Prepared("localhost:5000/cade/sandbox"), null, SampleRun.Request());

        Assert.Equal("localhost:5000/cade/sandbox", provenance.AgentVersion.Version);
    }

    [Fact]
    public void Model_falls_back_to_the_configured_model()
    {
        var withoutSession = SampleRun.Agent() with { Session = null };

        Assert.Equal("configured-model", _factory.For(SampleRun.Prepared(), null, SampleRun.Request()).Model);
        Assert.Equal("configured-model", _factory.For(SampleRun.Prepared(), withoutSession, SampleRun.Request()).Model);
        Assert.Equal("claude-sonnet-5-5", _factory.For(SampleRun.Prepared(), SampleRun.Agent(), SampleRun.Request()).Model);
    }

    [Fact]
    public void Review_run_falls_back_to_the_review_model()
    {
        var withoutSession = SampleRun.Agent() with { Session = null };

        Assert.Equal("review-model", _factory.For(SampleRun.Prepared(), null, SampleRun.Request(RunKind.Review)).Model);
        Assert.Equal("review-model", _factory.For(SampleRun.Prepared(), withoutSession, SampleRun.Request(RunKind.Review)).Model);
        Assert.Equal(
            "configured-model", _factory.For(SampleRun.Prepared(), withoutSession, SampleRun.Request(RunKind.Fix)).Model);
        Assert.Equal(
            "claude-sonnet-5-5", _factory.For(SampleRun.Prepared(), SampleRun.Agent(), SampleRun.Request(RunKind.Review)).Model);
    }
}
