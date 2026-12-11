using Apss.Worker.Agent;

namespace Apss.Tests.Agent;

public sealed class PromptRendererTests
{
    [Fact]
    public void Renders_all_placeholders()
    {
        var result = PromptRenderer.Render(
            "{{repo}} on {{branch}}",
            new Dictionary<string, string> { ["repo"] = "a/b", ["branch"] = "agent/t1" });

        Assert.Equal("a/b on agent/t1", result);
    }

    [Fact]
    public void Values_are_not_expanded_again()
    {
        var result = PromptRenderer.Render(
            "{{task}}",
            new Dictionary<string, string> { ["task"] = "Show {{title}} in the header" });

        Assert.Equal("Show {{title}} in the header", result);
    }

    [Fact]
    public void Placeholder_without_value_throws()
    {
        Assert.Throws<InvalidOperationException>(
            () => PromptRenderer.Render("{{repo}} {{branch}}", new Dictionary<string, string> { ["repo"] = "a/b" }));
    }

    [Fact]
    public void Value_without_placeholder_throws()
    {
        Assert.Throws<InvalidOperationException>(
            () => PromptRenderer.Render(
                "{{repo}}",
                new Dictionary<string, string> { ["repo"] = "a/b", ["branch"] = "agent/t1" }));
    }
}
