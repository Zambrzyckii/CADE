using System.Globalization;
using System.Text.Json;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.ClaudeCode.Answers.Verdict;
using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Reviews;
using Cade.Domain.Secrets;
using Cade.Tests.Support;

namespace Cade.Tests.Adapters.ClaudeCode;

public sealed class ClaudeCodeCliTests
{
    private static readonly ClaudeCodeCli Cli = new();

    [Fact]
    public void Init_line_becomes_SessionStarted()
    {
        const string line =
            """{"type":"system","subtype":"init","session_id":"s-1","model":"claude-sonnet-5-5","claude_code_version":"2.1.340"}""";

        Assert.Equal<AgentEvent>([new SessionStarted("s-1", "claude-sonnet-5-5", "2.1.340")], Cli.ParseLine(line, null));
    }

    [Fact]
    public void Assistant_tool_uses_become_ToolCalled_in_order()
    {
        const string line =
            """{"type":"assistant","message":{"content":[{"type":"text","text":"x"},{"type":"tool_use","name":"Bash","input":{}},{"type":"tool_use","name":"Read","input":{}}]}}""";

        Assert.Equal<AgentEvent>(
            [
                new AgentSaid("x"),
                new ToolCalled(ToolName: "Bash", CallId: null, Detail: null),
                new ToolCalled(ToolName: "Read", CallId: null, Detail: null)
            ],
            Cli.ParseLine(line, null));
    }

    [Fact]
    public void Result_line_becomes_SessionFinished()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"total_cost_usd":0.12,"duration_ms":5300,"session_id":"s-1","stop_reason":"end_turn"}""";

        Assert.Equal<AgentEvent>(
            [new SessionFinished("s-1", "success", false, 2, 0.12m, 5300, "end_turn")], Cli.ParseLine(line, null));
    }

    [Fact]
    public void Result_without_optional_fields_has_nulls()
    {
        const string line =
            """{"type":"result","subtype":"error_max_turns","is_error":true,"num_turns":30,"session_id":"s-1"}""";

        Assert.Equal<AgentEvent>(
            [new SessionFinished("s-1", "error_max_turns", true, 30, null, null, null)], Cli.ParseLine(line, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"type\":\"result\",\"subtype\":")]
    [InlineData("{\"type\":\"stream_event\"}")]
    [InlineData("[1,2]")]
    [InlineData("{\"type\":\"result\",\"subtype\":\"success\"}")]
    [InlineData("{\"type\":\"\\ud800\"}")]
    [InlineData(
        "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"num_turns\":1,\"session_id\":\"s\",\"\\ud800\":1}")]
    [InlineData("{\"\\ud800\":1}")]
    [InlineData("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"\\ud800\":1}]}}")]
    [InlineData("{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"name\":\"\\ud800\"}]}}")]
    public void Noise_and_unknown_lines_yield_nothing(string line)
    {
        Assert.Empty(Cli.ParseLine(line, null));
    }

    [Fact]
    public void Builds_the_exact_command_line()
    {
        var command = Cli.BuildCommand(new AgentInvocation("Do the thing.", "claude-sonnet-5-5", "high", 30, 2m), Secrets());

        Assert.Equal(
            [
                "claude", "-p", "Do the thing.", "--output-format", "stream-json", "--verbose", "--model", "claude-sonnet-5-5",
                "--effort", "high", "--max-turns", "30", "--max-budget-usd", "2", "--permission-mode", "bypassPermissions"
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
        var command = Cli.BuildCommand(new AgentInvocation("Do the thing.", "claude-sonnet-5-5", "high", 30, 2m), Secrets());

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
            var command = Cli.BuildCommand(
                new AgentInvocation("Do the thing.", "claude-sonnet-5-5", "high", 30, 2.5m), Secrets());

            var budget = command.Arguments[command.Arguments.ToList().IndexOf("--max-budget-usd") + 1];
            Assert.Equal("2.5", budget);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Verdict_request_adds_the_json_schema()
    {
        var withVerdict = Cli.BuildCommand(
            new AgentInvocation("Review it.", "claude-sonnet-5-5", "high", 30, 2m, Answer: AnswerKind.Verdict), Secrets());
        var without = Cli.BuildCommand(new AgentInvocation("Review it.", "claude-sonnet-5-5", "high", 30, 2m), Secrets());

        var arguments = withVerdict.Arguments.ToList();
        var flag = arguments.IndexOf("--json-schema");
        Assert.True(flag > 0);
        Assert.Equal(ReviewVerdictSchema.Json, arguments[flag + 1]);
        Assert.Equal("--max-budget-usd", arguments[flag - 2]);
        Assert.DoesNotContain("--json-schema", without.Arguments);
    }

    [Fact]
    public void Schema_is_closed_and_requires_every_field()
    {
        using var schema = JsonDocument.Parse(ReviewVerdictSchema.Json);
        var root = schema.RootElement;
        var finding = root.GetProperty("properties").GetProperty("findings").GetProperty("items");

        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.False(finding.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(
            ["decision", "reasons", "recommendation", "findings"],
            root.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(["text"], finding.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void Result_with_a_valid_verdict_yields_it()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1","structured_output":{"decision":"request_changes","reasons":["Missing guard"],"recommendation":"needs_owner","findings":[{"text":"Null is not handled","path":"src/A.cs"},{"text":"Naming"}]}}""";

        var events = Cli.ParseLine(line, AnswerKind.Verdict);

        Assert.Equal(2, events.Count);
        Assert.IsType<SessionFinished>(events[0]);
        var verdict = Assert.IsType<ReviewVerdict>(Assert.IsType<AnswerReturned>(events[1]).Answer);
        Assert.Equal(ReviewApproval.RequestChanges, verdict.Approval);
        Assert.Equal(["Missing guard"], verdict.Reasons);
        Assert.Equal(MergeRecommendation.NeedsOwner, verdict.Recommendation);
        Assert.Equal(["Null is not handled", "Naming"], verdict.Findings.Select(f => f.Text));
        Assert.Equal(["src/A.cs", null], verdict.Findings.Select(f => f.Path));
    }

    [Fact]
    public void Result_without_structured_output_has_no_verdict()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1"}""";

        Assert.IsType<SessionFinished>(Assert.Single(Cli.ParseLine(line, AnswerKind.Verdict)));
    }

    public static TheoryData<string> MalformedVerdicts => new()
    {
        """{"decision":"maybe","reasons":[],"recommendation":"merge_as_is","findings":[]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[],"extra":1}""",
        """{"decision":"approve","reasons":"fine","recommendation":"merge_as_is","findings":[]}""",
        """{"decision":"request_changes","reasons":[],"recommendation":"needs_owner","findings":[]}""",
        """{"decision":"approve","reasons":[],"findings":[]}"""
    };

    public static TheoryData<string> WrongKindVerdicts => new()
    {
        """{"decision":"approve","reasons":[1],"recommendation":"merge_as_is","findings":[]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":5}]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"x","path":7}]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"x","extra":true}]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":["x"]}""",
        """{"decision":1,"reasons":[],"recommendation":"merge_as_is","findings":[]}""",
        """{"decision":"approve","reasons":null,"recommendation":"merge_as_is","findings":{}}""",
        """["approve"]""",
        """{"decision":"approve","reasons":["\ud800"],"recommendation":"merge_as_is","findings":[]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"x","path":"\ud800"}]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"x","\ud800":1}]}""",
        """{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[],"\ud800":1}"""
    };

    [Theory]
    [MemberData(nameof(MalformedVerdicts))]
    [MemberData(nameof(WrongKindVerdicts))]
    public void Malformed_verdict_is_ignored(string structuredOutput)
    {
        var line =
            $$"""{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1","structured_output":{{structuredOutput}}}""";

        Assert.IsType<SessionFinished>(Assert.Single(Cli.ParseLine(line, AnswerKind.Verdict)));
    }

    [Fact]
    public void Verdict_that_breaks_a_domain_rule_reads_as_no_verdict()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1","structured_output":"""
            + """{"decision":"request_changes","reasons":[],"recommendation":"needs_owner","findings":[]}}""";

        var events = Cli.ParseLine(line, AnswerKind.Verdict);

        Assert.IsType<SessionFinished>(Assert.Single(events));
    }

    [Fact]
    public void Structured_output_tool_call_is_only_a_tool_call()
    {
        const string line =
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"StructuredOutput","input":{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[]}}]}}""";

        Assert.Equal<AgentEvent>(
            [new ToolCalled(ToolName: "StructuredOutput", CallId: null, Detail: null)], Cli.ParseLine(line, AnswerKind.Verdict));
    }

    [Theory]
    [InlineData("""{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[],"note":"x"}""")]
    [InlineData("""{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"t","line":3}]}""")]
    [InlineData("""{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[],"decision":"approve"}""")]
    [InlineData("""{"decision":"approve","reasons":[],"recommendation":"merge_as_is","findings":[{"text":"t","text":"t"}]}""")]
    public void Verdict_with_an_extra_key_is_refused(string structuredOutput)
    {
        var line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1","structured_output":"""
            + structuredOutput + "}";

        Assert.IsType<SessionFinished>(Assert.Single(Cli.ParseLine(line, AnswerKind.Verdict)));
    }

    [Fact]
    public void Event_with_an_unpaired_surrogate_in_a_property_name_yields_nothing()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":1,"session_id":"s","zz\ud800":1}""";

        Assert.Empty(Cli.ParseLine(line, null));
    }

    [Fact]
    public void Parses_init_with_unknown_fields_and_a_version_of_another_kind()
    {
        const string line =
            """{"type":"system","subtype":"init","cwd":"/workspace","session_id":"s-1","model":"m","claude_code_version":2}""";

        Assert.Equal<AgentEvent>([new SessionStarted(SessionId: "s-1", Model: "m", CliVersion: null)], Cli.ParseLine(line, null));
    }

    [Fact]
    public void Parses_assistant_tool_uses_around_items_it_cannot_read()
    {
        const string line =
            """{"type":"assistant","message":{"id":"m-1","content":["x",{"type":"tool_use","name":"Bash","input":{}},"""
            + """{"type":"tool_use","name":7},{"type":"tool_use","name":"Read","input":{}}]}}""";

        Assert.Equal<AgentEvent>(
            [
                new ToolCalled(ToolName: "Bash", CallId: null, Detail: null),
                new ToolCalled(ToolName: "Read", CallId: null, Detail: null)
            ],
            Cli.ParseLine(line, null));
    }

    [Fact]
    public void Parses_result_with_unknown_fields_and_optional_fields_of_another_kind()
    {
        const string line =
            """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"session_id":"s-1","usage":"""
            + """{"input_tokens":1},"total_cost_usd":"0.12","duration_ms":9223372036854775808,"stop_reason":5}""";

        Assert.Equal<AgentEvent>(
            [
                new SessionFinished(
                    SessionId: "s-1", Subtype: "success", IsError: false, NumTurns: 2, TotalCostUsd: null, DurationMs: null,
                    StopReason: null)
            ],
            Cli.ParseLine(line, null));
    }

    [Fact]
    public void Parser_returns_text_tool_details_and_tool_ends()
    {
        var slow = File.ReadLines(Path.Combine(RepositoryRoot.Path, "tests", "Cade.Tests", "FakeClaude", "slow.jsonl"));
        const string thinking =
            """{"type":"assistant","message":{"content":[{"type":"thinking","thinking":"x"},"""
            + """{"type":"tool_use","id":"toolu_slow_3","name":"TodoWrite","input":{"todos":[]}}]}}""";
        const string otherShapes =
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":7,"name":"Bash","input":"ls"}]}}""";

        var events = slow.Append(thinking).Append(otherShapes).SelectMany(line => Cli.ParseLine(line, null)).ToList();

        Assert.Equal(
            [
                typeof(SessionStarted), typeof(AgentSaid), typeof(ToolCalled), typeof(ToolReturned), typeof(AgentSaid),
                typeof(ToolCalled), typeof(ToolReturned), typeof(AgentSaid), typeof(SessionFinished), typeof(ToolCalled),
                typeof(ToolCalled)
            ],
            events.Select(e => e.GetType()));
        Assert.Equal("I read the readme first. My token is @CLAUDE_TOKEN@.", Assert.IsType<AgentSaid>(events[1]).Text);
        Assert.Equal(
            new ToolCalled(ToolName: "Bash", CallId: "toolu_slow_1", Detail: "GH_TOKEN=@MADE_UP_TOKEN@ gh api user"),
            events[2]);
        Assert.Equal(new ToolReturned("toolu_slow_1", IsError: false), events[3]);
        Assert.Equal(new ToolReturned("toolu_slow_2", IsError: true), events[6]);
        Assert.Equal(new ToolCalled(ToolName: "TodoWrite", CallId: "toolu_slow_3", Detail: null), events[9]);
        Assert.Equal(new ToolCalled(ToolName: "Bash", CallId: null, Detail: null), events[10]);
    }

    private static SecretSet Secrets() =>
        new([new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-claude-token")]);
}
