using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Errors;

namespace Cade.Tests.Application;

public sealed class WritableLabelTests
{
    [Fact]
    public void Unknown_label_is_rejected_at_parse()
    {
        var error = Assert.Throws<InvalidInputException>(() => WritableLabel.Parse(AgentLabels.Start));

        Assert.Equal("Label 'agent' is invalid, it is not one CADE writes.", error.Message);
    }
}
