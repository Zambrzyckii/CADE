using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Labels;

namespace Cade.Tests.Application.Outbox.Labels;

public sealed class OwnerLabelTests
{
    [Fact]
    public void The_six_labels_of_CADE_are_refused_in_any_case()
    {
        string[] names = [AgentLabels.Start, .. AgentLabels.Writable];

        Assert.Equal(6, names.Length);
        Assert.All(
            [.. names, .. names.Select(name => name.ToUpperInvariant())],
            name => Assert.False(OwnerLabel.TryParse(name, out _, out _)));
    }

    [Fact]
    public void A_name_with_a_slash_a_space_and_a_percent_sign_is_a_label()
    {
        Assert.True(OwnerLabel.TryParse("trial/needs 100%", out var label, out _));
        Assert.Equal("trial/needs 100%", label.Value);
    }

    [Fact]
    public void An_empty_a_long_and_a_padded_name_are_refused()
    {
        string[] names = ["", new string('a', 51), " bug", "bug ", "needs\nwork", ".", ".."];

        Assert.All(names, name => Assert.False(OwnerLabel.TryParse(name, out _, out _)));
    }
}
