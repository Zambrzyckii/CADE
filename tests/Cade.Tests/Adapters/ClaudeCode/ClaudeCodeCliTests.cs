using System.Globalization;
using Cade.Adapters.ClaudeCode;
using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;

namespace Cade.Tests.Adapters.ClaudeCode;

public sealed class ClaudeCodeCliTests
{
    private static readonly ClaudeCodeCli Cli = new();

    [Fact]
    public void Init_line_becomes_SessionStarted()
    {
        const string line =
            """{"type":"system","subtype":"init","session_id":"s-1","model":"claude-sonnet-5-5","claude_code_version":"2.1.340"}""";

        Assert.Equal<AgentEvent>([new SessionStarted("s-1", "claude-sonnet-5-5", "2.1.340")], Cli.ParseLine(line));
    }

    [Fact]
    public void Assistant_tool_uses_become_ToolCalled_in_order()
    {
        const string line =
            """{"type":"assistant","message":{"content":[{"type":"text","text":"x"},{"type":"tool_use","name":"Bash","input":{}},{"type":"tool_use","name":"Read","input":{}}]}}""";

        Assert.Equal<AgentEvent>([new ToolCalled("Bash"), new ToolCalled("Read")], Cli.ParseLine(line));
    }

    [Fact]
    public void Result_line_becomes_SessionFinished()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"total_cost_usd":0.12,"duration_ms":5300,"session_id":"s-1","stop_reason":"end_turn"}""";

        Assert.Equal<AgentEvent>([new SessionFinished("s-1", "success", false, 2, 0.12m, 5300, "end_turn")], Cli.ParseLine(line));
    }

    [Fact]
    public void Result_without_optional_fields_has_nulls()
    {
        const string line =
            """{"type":"result","subtype":"error_max_turns","is_error":true,"num_turns":30,"session_id":"s-1"}""";

        Assert.Equal<AgentEvent>([new SessionFinished("s-1", "error_max_turns", true, 30, null, null, null)], Cli.ParseLine(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"type\":\"result\",\"subtype\":")]
    [InlineData("{\"type\":\"stream_event\"}")]
    [InlineData("[1,2]")]
    [InlineData("{\"type\":\"result\",\"subtype\":\"success\"}")]
    [InlineData("{\"type\":\"\\ud800\"}")]
    [InlineData("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"name\":\"\\ud800\"}]}}")]
    public void Noise_and_unknown_lines_yield_nothing(string line)
    {
        Assert.Empty(Cli.ParseLine(line));
    }

    [Fact]
    public void Builds_the_exact_command_line()
    {
        var command = Cli.BuildCommand(new AgentInvocation("Do the thing.", "claude-sonnet-5-5", 30, 2m), Secrets());

        Assert.Equal(
            [
                "claude", "-p", "Do the thing.", "--output-format", "stream-json", "--verbose", "--model", "claude-sonnet-5-5",
                "--max-turns", "30", "--max-budget-usd", "2", "--permission-mode", "bypassPermissions"
            ],
            command.Arguments);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["CLAUDE_CODE_OAUTH_TOKEN"] = "test-claude-token",
                ["BASH_DEFAULT_TIMEOUT_MS"] = "600000",
                ["BASH_MAX_TIMEOUT_MS"] = "1800000"
            },
            command.Environment);
    }

    [Fact]
    public void Command_raises_the_bash_time_limits()
    {
        var command = Cli.BuildCommand(new AgentInvocation("Do the thing.", "claude-sonnet-5-5", 30, 2m), Secrets());

        Assert.Equal("600000", command.Environment["BASH_DEFAULT_TIMEOUT_MS"]);
        Assert.Equal("1800000", command.Environment["BASH_MAX_TIMEOUT_MS"]);
        Assert.Equal("test-claude-token", command.Environment["CLAUDE_CODE_OAUTH_TOKEN"]);
    }

    [Fact]
    public void Budget_is_written_with_the_invariant_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var command = Cli.BuildCommand(new AgentInvocation("Do the thing.", "claude-sonnet-5-5", 30, 2.5m), Secrets());

            var budget = command.Arguments[command.Arguments.ToList().IndexOf("--max-budget-usd") + 1];
            Assert.Equal("2.5", budget);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static SecretSet Secrets() =>
        new([new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-claude-token")]);
}
