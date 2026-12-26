using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Domain.Repositories;

public sealed class BranchNameTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("main\n")]
    [InlineData("ma in")]
    [InlineData("main\t")]
    public void Rejects_empty_whitespace_and_control_characters(string value)
    {
        Assert.Throws<InvalidInputException>(() => BranchName.Parse(value));
    }

    [Fact]
    public void Accepts_a_branch_with_slashes_and_dots()
    {
        Assert.Equal("release/1.0", BranchName.Parse("release/1.0").Value);
    }

    [Fact]
    public void BranchName_rejects_a_space()
    {
        var error = Assert.Throws<InvalidInputException>(() => BranchName.Parse("ma in"));

        Assert.Equal("Branch 'ma in' is invalid, it must be a name without whitespace or control characters.", error.Message);
    }
}
