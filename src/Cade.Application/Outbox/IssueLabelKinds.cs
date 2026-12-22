using Cade.Application.Intake;

namespace Cade.Application.Outbox;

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
