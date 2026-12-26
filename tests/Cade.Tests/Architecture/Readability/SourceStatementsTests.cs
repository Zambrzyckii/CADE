namespace Cade.Tests.Architecture.Readability;

public sealed class SourceStatementsTests
{
    public static TheoryData<string, int[]> LambdaCases => new()
    {
        { "Run(\n    () => Work(),\n    ct);", [2] },
        { "Run(\n    async item =>\n    {\n        await Work(item);\n    },\n    ct);", [2] },
        { "Run(\n    static (left, right) => left + right);", [2] },
        { "Run(\"(\",\n    item => item);", [2] },
        { "Run(() => Work(), ct);", [] },
        { "var open = items.Where(item =>\n    item.IsOpen);", [] },
        { "var work = () => Work();\nRun(work, ct);", [] },
        { "Stored(\n    key: slug, parse: () => Parse(slug));", [] },
        { "var name = kind switch\n{\n    1 => \"one\",\n    _ => \"other\",\n};", [] },
        { "var text = \"\"\"\n    Run(\n    item => item);\n    \"\"\";", [] },
    };

    public static TheoryData<string, int[]> ConditionCases => new()
    {
        { "if (left\n    && right)\n{\n}", [2] },
        { "if (left ||\n    right)\n{\n}", [1] },
        { "return left\n    || middle\n    || right;", [2, 3] },
        { "if (left && right)\n{\n}", [] },
        { "var both = left && right;\nreturn both || other;", [] },
        { "var sql = \"\"\"\n    where left\n    || right\n    \"\"\";", [] },
        { "var left = 1;\n// && right\nvar other = 2;", [] },
    };

    public static TheoryData<string, int[]> ArmCases => new()
    {
        { "var made = kind switch\n{\n    Kind.One =>\n        Make(1),\n    _ => Make(2),\n};", [3] },
        { "var made = kind switch {\n    Kind.One =>\n        Make(1),\n};", [2] },
        { "var made = kind switch\n{\n    Kind.One\n        when ready => 1,\n    _ => 2,\n};", [4] },
        { "var known = kind is Kind.One or Kind.Two\n    or Kind.Three;", [2] },
        { "var known = kind is > 1\n    and < 9;", [2] },
        { "var made = kind switch\n{\n    Kind.One => Make(\n        1),\n    _ => Make(2),\n};", [] },
        { "var made = kind switch\n{\n    Kind.One => items.Select(item =>\n        item.Name),\n    _ => [],\n};", [] },
        { "Func<int, int> twice = number =>\n    number * 2;", [] },
        { "switch (kind)\n{\n    case Kind.One:\n        Run(item =>\n            item);\n        break;\n}", [] },
        { "try\n{\n    Work();\n}\ncatch (IOException error)\n    when (error.HResult == 5)\n{\n}", [] },
        { "var order = 1;\nvar android = 2;\nvar whenever = 3;", [] },
    };

    [Theory]
    [MemberData(nameof(LambdaCases))]
    public void Finds_a_lambda_that_starts_a_line_of_an_argument_list(string code, int[] expected) =>
        Assert.Equal(expected, SourceStatements.LambdasThatStartAnArgumentLine(code));

    [Theory]
    [MemberData(nameof(ConditionCases))]
    public void Finds_a_condition_that_continues_on_a_next_line(string code, int[] expected) =>
        Assert.Equal(expected, SourceStatements.ConditionsOverLines(code));

    [Theory]
    [MemberData(nameof(ArmCases))]
    public void Finds_an_arm_or_a_pattern_that_continues_on_a_next_line(string code, int[] expected) =>
        Assert.Equal(expected, SourceStatements.ArmsOverLines(code));
}
