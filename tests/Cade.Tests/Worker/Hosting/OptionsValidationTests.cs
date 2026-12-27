using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Worker.Hosting;

public sealed class OptionsValidationTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public static TheoryData<string, string, string> InvalidValues { get; } = new()
    {
        { "Cade:Agent:Model", "\"\"", "must not be empty" },
        { "Cade:Agent:Effort", "\"hihg\"", "must be one of low, medium, high, xhigh, max" },
        { "Cade:Agent:MaxTurns", "0", "must be at least 1" },
        { "Cade:Agent:MaxBudgetUsd", "0", "must be above 0" },
        { "Cade:Agent:TimeoutSeconds", "0", "must be at least 1" },
        { "Cade:Review:Model", "\"\"", "must not be empty" },
        { "Cade:Review:Effort", "\"hihg\"", "must be one of low, medium, high, xhigh, max" },
        { "Cade:Review:MaxTurns", "0", "must be at least 1" },
        { "Cade:Review:MaxBudgetUsd", "0", "must be above 0" },
        { "Cade:Review:TimeoutSeconds", "0", "must be at least 1" },
        { "Cade:Sandbox:Image", "\"\"", "must be a valid image reference" },
        { "Cade:Sandbox:MemoryBytes", "0", "must be above 0" },
        { "Cade:Sandbox:Cpus", "0", "must be above 0" },
        { "Cade:Docker:ProxyUrl", "\"ftp://x\"", "must be an absolute http URL" },
        { "Cade:Docker:ProxyContainer", "\"\"", "must not be empty" },
        { "Cade:Harness:Path", "\"\"", "must not be empty" },
        { "Cade:GitHub:CloneUrlTemplate", "\"https://github.com/x.git\"", "must contain {0}" },
        { "Cade:GitHub:ApiBaseUrl", "\"http://api.github.com/\"", "must be an absolute https URL" },
        { "Cade:Queue:Concurrency", "0", "must be at least 1" },
        { "Cade:Queue:RenewSeconds", "0", "must be at least 1" },
        { "Cade:Postgres:ConnectionString", "\"\"", "must not be empty" },
        { "Cade:Telemetry:OtlpEndpoint", "\"127.0.0.1:4317\"", "must be empty or an absolute http or https URL" },
        { "Cade:Kafka:BootstrapServers", "\"kafka\"", "must be empty or a list of host:port entries with commas" },
        { "Cade:Spans:RetentionDays", "-1", "must be from 0 to 3650" },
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
    public async Task Invalid_value_prints_only_its_message_under_the_shipped_log_levels()
    {
        _fixture.Set("Logging:LogLevel:Default", "Information");
        _fixture.Set("Logging:LogLevel:Microsoft", "Warning");
        _fixture.Set("Cade:Agent:MaxTurns", 0);
        var logs = new CapturingLoggerProvider();

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments,
            services =>
            {
                services.RemoveAll<ILoggerProvider>();
                services.AddSingleton<ILoggerProvider>(logs);
            });

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("Cade:Agent:MaxTurns must be at least 1." + Environment.NewLine, result.Error);
        Assert.Empty(logs.Entries);
    }

    [Fact]
    public async Task Several_invalid_values_are_all_reported()
    {
        _fixture.Set("Cade:Agent:MaxTurns", 0);
        _fixture.Set("Cade:Docker:ProxyContainer", "");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Cade:Agent:MaxTurns must be at least 1.", result.Error);
        Assert.Contains("Cade:Docker:ProxyContainer must not be empty.", result.Error);
        Assert.DoesNotContain("One or more errors occurred", result.Error);
    }

    [Fact]
    public async Task Unconvertible_value_names_its_section()
    {
        _fixture.Set("Logging:LogLevel:Default", "Information");
        _fixture.Set("Logging:LogLevel:Microsoft", "Warning");
        _fixture.Set("Cade:Agent:MaxTurns", "abc");
        _fixture.Set("Cade:Docker:ProxyContainer", "");
        var logs = new CapturingLoggerProvider();

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments,
            services =>
            {
                services.RemoveAll<ILoggerProvider>();
                services.AddSingleton<ILoggerProvider>(logs);
            });

        Assert.Equal(3, result.ExitCode);
        var line = Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(
            "Failed to convert configuration value 'abc' at 'Cade:Agent:MaxTurns' to type 'System.Int32'."
            + " Cade:Agent cannot be read.",
            line);
        Assert.Empty(logs.Entries);
    }

    [Fact]
    [Trait("Category", "Postgres")]
    public async Task Valid_configuration_starts()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        _fixture.UseDatabase(database);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(0, result.ExitCode);
    }
}
