using Apss.Worker.Agent;

namespace Apss.Tests.Agent;

public sealed class StreamJsonParserTests
{
    [Fact]
    public void Init_line_becomes_SessionStarted()
    {
        const string line =
            """{"type":"system","subtype":"init","session_id":"s-1","model":"claude-sonnet-5-5","claude_code_version":"2.1.340"}""";

        Assert.Equal<AgentEvent>([new SessionStarted("s-1", "claude-sonnet-5-5", "2.1.340")], StreamJsonParser.Parse(line));
    }

    [Fact]
    public void Assistant_tool_uses_become_ToolCalled_in_order()
    {
        const string line =
            """{"type":"assistant","message":{"content":[{"type":"text","text":"x"},{"type":"tool_use","name":"Bash","input":{}},{"type":"tool_use","name":"Read","input":{}}]}}""";

        Assert.Equal<AgentEvent>([new ToolCalled("Bash"), new ToolCalled("Read")], StreamJsonParser.Parse(line));
    }

    [Fact]
    public void Result_line_becomes_RunFinished()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"total_cost_usd":0.12,"duration_ms":5300,"session_id":"s-1","stop_reason":"end_turn"}""";

        Assert.Equal<AgentEvent>([new RunFinished("s-1", "success", false, 2, 0.12m, 5300, "end_turn")], StreamJsonParser.Parse(line));
    }

    [Fact]
    public void Result_without_optional_fields_has_nulls()
    {
        const string line =
            """{"type":"result","subtype":"error_max_turns","is_error":true,"num_turns":30,"session_id":"s-1"}""";

        Assert.Equal<AgentEvent>([new RunFinished("s-1", "error_max_turns", true, 30, null, null, null)], StreamJsonParser.Parse(line));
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
        Assert.Empty(StreamJsonParser.Parse(line));
    }
}
