using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Domain.Repositories;

public sealed class CommitIdTests
{
    [Fact]
    public void Full_lowercase_hex_id_parses()
    {
        const string sha = "0123456789abcdef0123456789abcdef01234567";

        var id = CommitId.Parse(sha);

        Assert.Equal(sha, id.Value);
        Assert.Equal(sha, id.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF01")]
    public void Short_or_uppercase_ids_are_rejected(string value)
    {
        var error = Assert.Throws<InvalidInputException>(() => CommitId.Parse(value));

        Assert.Contains($"Commit id '{value}'", error.Message);
    }

    [Fact]
    public void CommitId_rejects_a_short_id()
    {
        var error = Assert.Throws<InvalidInputException>(() => CommitId.Parse("abc"));

        Assert.Equal("Commit id 'abc' is invalid, it must be 40 lowercase hexadecimal characters.", error.Message);
    }

    [Fact]
    public void TryParse_takes_a_full_id_and_names_the_rule_of_a_bad_one()
    {
        const string sha = "0123456789abcdef0123456789abcdef01234567";

        Assert.True(CommitId.TryParse(sha, out var id, out var none));
        Assert.Equal(sha, id.Value);
        Assert.Null(none);

        Assert.False(CommitId.TryParse("abc", out var missing, out var rule));
        Assert.Null(missing);
        Assert.Equal("it must be 40 lowercase hexadecimal characters", rule);
    }
}
