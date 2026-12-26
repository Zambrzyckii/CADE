using Cade.Application.Verification.Ladder;
using Cade.Domain.Errors;

namespace Cade.Tests.Application.Verification.Ladder;

public sealed class PendingScenariosTests
{
    [Fact]
    public void Lines_are_read_with_comments_and_blank_lines_ignored()
    {
        const string text =
            "# Scenarios waiting for their implementation.\r\n\r\n   \r\nadd-document-approval Alice_adds_a_document.v2\n"
            + "# another comment\nadd-document-approval Bob_rejects_a_document\nother-spec Alice_adds_a_document\n";

        var lines = PendingScenarios.Parse(text, "pending.txt");

        Assert.Equal(
            [
                ("add-document-approval", "Alice_adds_a_document.v2"),
                ("add-document-approval", "Bob_rejects_a_document"),
                ("other-spec", "Alice_adds_a_document"),
            ],
            lines.Select(line => (line.Task.Value, line.Scenario)));
    }

    [Fact]
    public void Missing_file_has_no_lines()
    {
        Assert.Empty(PendingScenarios.Parse(null, "pending.txt"));
        Assert.Empty(PendingScenarios.Parse(string.Empty, "pending.txt"));
    }

    [Theory]
    [InlineData("t1")]
    [InlineData("t1  name")]
    [InlineData(" t1 name")]
    [InlineData("T1 name")]
    [InlineData("t1 na me")]
    [InlineData("t1 name!")]
    public void Malformed_line_is_rejected(string line)
    {
        var error = Assert.Throws<InvalidInputException>(
            () => PendingScenarios.Parse($"# comment\nt1 fine_name\n{line}\n", "tests/pending.txt"));

        Assert.StartsWith("tests/pending.txt line 3 is invalid, ", error.Message);
        Assert.EndsWith(".", error.Message);
        Assert.DoesNotContain(line, error.Message);
    }

    [Fact]
    public void Scenario_name_is_limited_to_200_characters()
    {
        var longest = new string('a', PendingScenarios.MaxScenarioLength);

        Assert.Equal(longest, PendingScenarios.Parse($"t1 {longest}", "pending.txt").Single().Scenario);
        Assert.Throws<InvalidInputException>(() => PendingScenarios.Parse($"t1 {longest}a", "pending.txt"));
    }

    [Fact]
    public void Repeated_scenario_is_rejected()
    {
        var error = Assert.Throws<InvalidInputException>(
            () => PendingScenarios.Parse("t1 same_name\nt2 other_name\nt2 same_name\n", "tests/pending.txt"));

        Assert.Equal("tests/pending.txt lists scenario 'same_name' twice.", error.Message);
    }
}
