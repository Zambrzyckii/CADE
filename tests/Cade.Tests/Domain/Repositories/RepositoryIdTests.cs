using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Domain.Repositories;

public sealed class RepositoryIdTests
{
    [Fact]
    public void Owner_and_name_are_split()
    {
        var id = RepositoryId.Parse("test/sample");

        Assert.Equal("test", id.Owner);
        Assert.Equal("sample", id.Name);
        Assert.Equal("test/sample", id.ToString());
    }

    [Fact]
    public void Name_may_contain_dots_underscores_and_dashes()
    {
        var id = RepositoryId.Parse("my-org/my_repo.js");

        Assert.Equal("my-org", id.Owner);
        Assert.Equal("my_repo.js", id.Name);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("test/.")]
    [InlineData("test/..")]
    [InlineData("a/b/c")]
    [InlineData("test/sample\n")]
    [InlineData("/sample")]
    [InlineData("test/")]
    [InlineData("te st/sample")]
    [InlineData("test_org/sample")]
    public void Rejects_names_that_leave_the_mirror_root(string value)
    {
        var ex = Assert.Throws<InvalidInputException>(() => RepositoryId.Parse(value));

        Assert.Equal($"Repository '{value}' is invalid, it must be written as <owner>/<name>.", ex.Message);
    }

    [Fact]
    public void RepositoryId_rejects_a_missing_slash()
    {
        var ex = Assert.Throws<InvalidInputException>(() => RepositoryId.Parse("sample"));

        Assert.Equal("Repository 'sample' is invalid, it must be written as <owner>/<name>.", ex.Message);
    }
}
