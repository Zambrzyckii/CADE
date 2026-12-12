namespace Cade.Tests.Worker;

public sealed class OptionsValidationTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public static TheoryData<string, string, string> InvalidValues { get; } = new()
    {
        { "Cade:Agent:Model", "\"\"", "must not be empty" },
        { "Cade:Agent:MaxTurns", "0", "must be at least 1" },
        { "Cade:Agent:MaxBudgetUsd", "0", "must be above 0" },
        { "Cade:Agent:TimeoutSeconds", "0", "must be at least 1" },
        { "Cade:Sandbox:Image", "\"\"", "must be a valid image reference" },
        { "Cade:Sandbox:MemoryBytes", "0", "must be above 0" },
        { "Cade:Sandbox:Cpus", "0", "must be above 0" },
        { "Cade:Docker:Network", "\"\"", "must not be empty" },
        { "Cade:Docker:ProxyUrl", "\"ftp://x\"", "must be an absolute http URL" },
        { "Cade:Harness:Path", "\"\"", "must not be empty" },
        { "Cade:GitHub:CloneUrlTemplate", "\"https://github.com/x.git\"", "must contain {0}" },
        { "Cade:GitHub:ApiBaseUrl", "\"http://api.github.com/\"", "must be an absolute https URL" },
    };

    public void Dispose() => _fixture.Dispose();

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public async Task Invalid_value_fails_start_with_exit_3(string key, string value, string message)
    {
        _fixture.Set(key, System.Text.Json.Nodes.JsonNode.Parse(value));

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains(key + " " + message, result.Error);
        Assert.Equal("", result.Out);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public async Task Several_invalid_values_are_all_reported()
    {
        _fixture.Set("Cade:Agent:MaxTurns", 0);
        _fixture.Set("Cade:Docker:Network", "");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Cade:Agent:MaxTurns must be at least 1.", result.Error);
        Assert.Contains("Cade:Docker:Network must not be empty.", result.Error);
        Assert.DoesNotContain("One or more errors occurred", result.Error);
    }

    [Fact]
    public async Task Valid_configuration_starts()
    {
        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(0, result.ExitCode);
    }
}
