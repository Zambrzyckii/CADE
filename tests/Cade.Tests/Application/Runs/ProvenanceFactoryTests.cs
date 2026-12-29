using Cade.Adapters.ClaudeCode;
using Cade.Application.Runs;

namespace Cade.Tests.Application.Runs;

public sealed class ProvenanceFactoryTests
{
    private const string ProfileModel = "profile-model";

    private readonly ProvenanceFactory _factory = new(new ClaudeCodeCli(), new SpyRuntime());

    [Fact]
    public void Agent_version_comes_from_the_session()
    {
        var provenance = _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), SampleRun.Agent(), ProfileModel);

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
            "9.9.9", _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), null, ProfileModel).AgentVersion.Version);
        Assert.Equal(
            "9.9.9",
            _factory.For(SampleRun.Prepared("cade/sandbox:9.9.9"), withoutSession, ProfileModel).AgentVersion.Version);
    }

    [Fact]
    public void Agent_version_without_a_tag_is_the_image_reference()
    {
        var provenance = _factory.For(SampleRun.Prepared("localhost:5000/cade/sandbox"), null, ProfileModel);

        Assert.Equal("localhost:5000/cade/sandbox", provenance.AgentVersion.Version);
    }

    [Fact]
    public void Model_falls_back_to_the_model_of_the_profile()
    {
        var withoutSession = SampleRun.Agent() with { Session = null };

        Assert.Equal(ProfileModel, _factory.For(SampleRun.Prepared(), null, ProfileModel).Model);
        Assert.Equal(ProfileModel, _factory.For(SampleRun.Prepared(), withoutSession, ProfileModel).Model);
        Assert.Equal("claude-sonnet-5-5", _factory.For(SampleRun.Prepared(), SampleRun.Agent(), ProfileModel).Model);
    }
}
