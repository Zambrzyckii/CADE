using Cade.Application.Intake;

namespace Cade.Application.Outbox;

internal static class WritableLabels
{
    public static void Require(IReadOnlyList<string> labels)
    {
        foreach (var label in labels)
        {
            if (!AgentLabels.Writable.Contains(label))
            {
                throw new OutboxRefusedException($"The factory never adds or removes the label '{label}'.");
            }
        }
    }
}
