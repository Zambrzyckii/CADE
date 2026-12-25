using Cade.Application.Intake.Labels;

namespace Cade.Application.Outbox.Issues;

public static class IssueLabelKinds
{
    extension(IssueLabelKind kind)
    {
        public string LabelName => kind switch
        {
            IssueLabelKind.Start => AgentLabels.Start,
            IssueLabelKind.Proposed => AgentLabels.Proposed,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }
}
