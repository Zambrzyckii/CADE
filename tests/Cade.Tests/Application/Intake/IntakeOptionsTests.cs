using System.Text.Json.Nodes;

namespace Cade.Tests.Application.Intake;

public sealed class IntakeOptionsTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Poll_interval_must_be_at_least_30()
    {
        _fixture.Set("Cade:Intake:PollSeconds", 29);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Cade:Intake:PollSeconds must be at least 30.", result.Error);
    }

    [Fact]
    public async Task Repository_must_be_owner_and_name()
    {
        _fixture.Set("Cade:Intake:Repositories", Repositories("claushh"));

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Repository 'claushh' is invalid, it must be written as <owner>/<name>.", result.Error);
    }

    [Fact]
    public async Task Repository_listed_twice_is_rejected()
    {
        _fixture.Set("Cade:Intake:Repositories", Repositories("Owner/Name", "owner/name"));

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Cade:Intake:Repositories lists owner/name twice.", result.Error);
    }

    private static JsonArray Repositories(params string[] repositories) =>
        new([.. repositories.Select(repository => (JsonNode)new JsonObject { ["Repository"] = repository })]);
}
