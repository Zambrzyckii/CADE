using Cade.Worker.CommandLine;

namespace Cade.Tests.Worker.CommandLine;

public sealed class CommandArgumentsTests
{
    [Fact]
    public void Worker_takes_no_options()
    {
        Assert.True(CommandArguments.TryParse(["worker"], out var arguments));
        Assert.IsType<WorkerArguments>(arguments);

        Assert.False(CommandArguments.TryParse(["worker", "x"], out var withOption));
        Assert.Null(withOption);
    }

    [Fact]
    public void Priority_defaults_to_zero()
    {
        Assert.True(
            CommandArguments.TryParse(["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main"], out var withoutPriority));
        Assert.Equal(0, Assert.IsType<EnqueueArguments>(withoutPriority).Priority);

        Assert.True(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main", "--priority", "-5"], out var negative));
        Assert.Equal(-5, Assert.IsType<EnqueueArguments>(negative).Priority);

        Assert.True(CommandArguments.TryParse(
            ["enqueue", "--priority", "12", "--repo", "a/b", "--task", "t.md", "--base", "main"], out var first));
        Assert.Equal(12, Assert.IsType<EnqueueArguments>(first).Priority);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("1.5")]
    [InlineData("")]
    public void Priority_must_be_an_integer(string value)
    {
        Assert.False(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main", "--priority", value], out var arguments));
        Assert.Null(arguments);
    }

    [Fact]
    public void Repeated_option_is_a_usage_error()
    {
        Assert.False(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--repo", "a/c", "--task", "t.md", "--base", "main"], out _));
        Assert.False(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main", "--priority", "1", "--priority", "2"], out _));
        Assert.False(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main", "--branch", "main"], out _));
        Assert.False(CommandArguments.TryParse(
            ["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main", "extra"], out _));
    }

    [Fact]
    public void Retry_takes_one_task()
    {
        Assert.True(CommandArguments.TryParse(["retry", "fix-login-page"], out var arguments));
        Assert.Equal("fix-login-page", Assert.IsType<RetryArguments>(arguments).Task);

        Assert.False(CommandArguments.TryParse(["retry"], out _));
        Assert.False(CommandArguments.TryParse(["retry", "a", "b"], out _));
    }
}
