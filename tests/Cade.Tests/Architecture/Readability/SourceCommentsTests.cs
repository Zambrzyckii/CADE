namespace Cade.Tests.Architecture.Readability;

public sealed class SourceCommentsTests
{
    public static TheoryData<string, int[]> Cases => new()
    {
        { "var a = 1;\n// why\nvar b = 2;", [2] },
        { "var a = 1; // trailing", [1] },
        { "/* block */\nvar a = 1;", [1] },
        { "var a = 1;\n/*\n two lines\n*/", [2] },
        { "//// four slashes", [1] },
        { "/// <summary>A fact.</summary>\nvar a = 1;", [] },
        { "var url = \"https://example.com\";", [] },
        { "var path = @\"C:\\a//b\";", [] },
        { "var text = $\"{name}//{other}\";", [] },
        { "var raw = \"\"\"\n// inside raw text\n\"\"\";", [] },
        { "var quote = '\"'; // after a quote character", [1] },
        { "var slash = '/';\nvar two = \"/\" + \"/\";", [] },
        { "var a = \"text\"; /* after a string */", [1] },
        { "var a = \"\\\"ftp://x\\\"\";", [] },
        { "var a = \"a \\\" b\"; // c", [1] },
        { "var a = $\"{f(\"it's\")}\";\n// c", [2] },
        { "var a = $\"{x.Trim('\"')}\";\n// c", [2] },
        { "var a = $\"{x.Split('\"')[0]}'s\";\n// c", [2] },
        { "#region it's here\n// c", [2] },
        { "/* a */ // b", [1] },
        { "#region it's a\\\n// c", [2] },
    };

    public static TheoryData<string, int[]> ForbiddenCases => new()
    {
        { "var a = 1;\n// why\nvar b = 2;", [] },
        { "    // indented\n    var a = 1;", [] },
        { "// one\n\n// two", [] },
        { "/// <summary>A fact.</summary>\n/// <summary>Two.</summary>\nvar a = 1;", [] },
        { "var a = 1; // trailing", [1] },
        { "/* block */\nvar a = 1;", [1] },
        { "//// four slashes", [1] },
        { "// one\n// two\nvar a = 1;", [1, 2] },
        { "var a = 1; // trailing\n// below", [1, 2] },
        { "var url = \"https://example.com\";", [] },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Finds_the_comments_outside_text(string code, int[] expected) =>
        Assert.Equal(expected, SourceComments.LinesIn(code));

    [Theory]
    [MemberData(nameof(ForbiddenCases))]
    public void Allows_only_a_line_comment_that_stands_alone(string code, int[] expected) =>
        Assert.Equal(expected, SourceComments.ForbiddenIn(code));
}
