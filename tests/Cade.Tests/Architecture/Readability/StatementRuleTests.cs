namespace Cade.Tests.Architecture.Readability;

public sealed class StatementRuleTests
{
    [Fact]
    public void No_lambda_starts_a_line_of_an_argument_list()
    {
        var offenders = OffendersOf(SourceStatements.LambdasThatStartAnArgumentLine);

        Assert.True(
            offenders.Count == 0,
            "Lambdas that start a line of an argument list, which stand on the line of their call or get a name: "
            + $"[{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_condition_continues_on_a_next_line()
    {
        var offenders = OffendersOf(SourceStatements.ConditionsOverLines);

        Assert.True(
            offenders.Count == 0,
            "Conditions that continue on a next line with || or &&, which are split into checks or get named parts: "
            + $"[{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void An_arm_of_a_switch_starts_its_result_on_the_line_of_its_pattern()
    {
        var offenders = OffendersOf(SourceStatements.ArmsOverLines);

        Assert.True(
            offenders.Count == 0,
            "Arms that end their line with => and patterns that continue with or, and or when, which call a method "
            + $"named for their case: [{string.Join(", ", offenders)}].");
    }

    private static List<string> OffendersOf(Func<string, IReadOnlyList<int>> linesOf)
    {
        var files = SourceFiles.Projects
            .Where(project => project.StartsWith("src/", StringComparison.Ordinal))
            .SelectMany(project => SourceFiles.FilesOf(project, ".cs"));

        return [.. files.SelectMany(file => OffendersIn(file, linesOf))];
    }

    private static IEnumerable<string> OffendersIn(string file, Func<string, IReadOnlyList<int>> linesOf) =>
        linesOf(File.ReadAllText(SourceFiles.FullPathOf(file))).Select(line => $"{file}:{line}");
}
