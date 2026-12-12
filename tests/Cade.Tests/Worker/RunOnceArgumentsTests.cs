using Cade.Worker.CommandLine;

namespace Cade.Tests.Worker;

public sealed class RunOnceArgumentsTests
{
    public static TheoryData<string[]> ValidOrders { get; } = new()
    {
        { ["run-once", "--repo", "acme/widgets", "--task", "tasks/fix-it.md", "--base", "main"] },
        { ["run-once", "--base", "main", "--repo", "acme/widgets", "--task", "tasks/fix-it.md"] },
    };

    public static TheoryData<string[]> Invalid { get; } = new()
    {
        { [] },
        { ["run", "--repo", "acme/widgets", "--task", "tasks/fix-it.md", "--base", "main"] },
        { ["run-once", "--repo", "acme/widgets", "--task", "tasks/fix-it.md"] },
        { ["run-once", "--repo", "acme/widgets", "--repo", "acme/other", "--base", "main"] },
        { ["run-once", "--repo", "acme/widgets", "--task", "tasks/fix-it.md", "--branch", "main"] },
        { ["run-once", "--repo", "acme/widgets", "--task", "tasks/fix-it.md", "--base", "main", "extra"] },
    };

    [Theory]
    [MemberData(nameof(ValidOrders))]
    public void Valid_arguments_in_any_order_parse(string[] args)
    {
        Assert.True(RunOnceArguments.TryParse(args, out var arguments));

        Assert.Equal("acme/widgets", arguments.Repository);
        Assert.Equal("tasks/fix-it.md", arguments.TaskPath);
        Assert.Equal("main", arguments.BaseBranch);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Invalid_arguments_are_a_usage_error(string[] args)
    {
        Assert.False(RunOnceArguments.TryParse(args, out var arguments));
        Assert.Null(arguments);
    }
}
