using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;

namespace Cade.Tests.Application.Verification.Changes;

public sealed class PathGlobTests
{
    [Theory]
    [InlineData("tests/**", "tests/a/b.cs", true)]
    [InlineData("tests/**", "testsx/a.cs", false)]
    [InlineData("**/*.md", "README.md", true)]
    [InlineData("**/*.md", "docs/a/b.md", true)]
    [InlineData("*.md", "docs/a.md", false)]
    [InlineData("web/src/**/*.spec.ts", "web/src/x.spec.ts", true)]
    [InlineData("web/src/**/*.spec.ts", "web/src/app/x.spec.ts", true)]
    [InlineData("web/tsconfig*.json", "web/tsconfig.app.json", true)]
    [InlineData("a?c", "abc", true)]
    [InlineData("a?c", "a/c", false)]
    [InlineData("Tests/**", "tests/x", false)]
    public void Pattern_matches_whole_paths(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, PathGlob.Parse(pattern).Matches(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/abs")]
    [InlineData("a/../b")]
    [InlineData("a//b")]
    [InlineData("a**b/c")]
    [InlineData("a\\b")]
    public void Invalid_pattern_is_rejected(string pattern)
    {
        var error = Assert.Throws<InvalidInputException>(() => PathGlob.Parse(pattern));

        Assert.Contains($"Path pattern '{pattern}' is invalid, ", error.Message);
    }

    [Fact]
    public void PathGlob_rejects_a_leading_slash()
    {
        var error = Assert.Throws<InvalidInputException>(() => PathGlob.Parse("/abs"));

        Assert.Equal("Path pattern '/abs' is invalid, it must not start with '/'.", error.Message);
    }
}
