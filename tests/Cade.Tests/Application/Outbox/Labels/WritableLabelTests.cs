using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Errors;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Outbox.Labels;

public sealed class WritableLabelTests
{
    [Fact]
    public void Unknown_label_is_rejected_at_parse()
    {
        var error = Assert.Throws<InvalidInputException>(() => WritableLabel.Parse(AgentLabels.Start));

        Assert.Equal("Label 'agent' is invalid, it is not one CADE writes.", error.Message);
    }

    [Fact]
    public void Start_label_needs_the_approving_comment_id()
    {
        var refused = Assert.Throws<InvalidInputException>(() => Payload(IssueLabelKind.Start, approvedBy: null));
        var proposed = Payload(IssueLabelKind.Proposed, approvedBy: null);

        Assert.Equal("An issue with the label agent needs the id of the owner's approving comment.", refused.Message);
        Assert.Equal(IssueLabelKind.Proposed, proposed.Label);
        Assert.Throws<InvalidInputException>(() => WritableLabel.Parse(AgentLabels.Start));
        Assert.Equal(AgentLabels.Proposed, WritableLabel.Parse("agent:proposed").Value);
    }

    private static CreateIssuePayload Payload(IssueLabelKind label, long? approvedBy) => new(
        Repository: RepositoryId.Parse("acme/widgets"),
        Body: new IssueBody(
            Title: TaskTitle.Parse("Add the widget list"),
            Goal: "List the widgets.",
            AcceptanceCriteria: "- [ ] The list shows every widget",
            Kind: TaskKind.Chore,
            Area: null,
            OutOfScope: null),
        Parent: null,
        DependsOnKeys: [],
        Label: label,
        ApprovedByCommentId: approvedBy,
        ReplacesTask: null);
}
