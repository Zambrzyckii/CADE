using Cade.Application.Outbox;
using Cade.Domain.Findings;

namespace Cade.Application.Night;

/// <summary>
/// Only a Filed carries an action, and it always does.
/// So no finding is stored as filed without the issue that the outbox opens for it.
/// </summary>
public abstract record TriagedFinding
{
    public abstract FindingVerdictItem Item { get; }

    public sealed record Filed(FindingVerdictItem.File File, PurposedOutboxAction Action) : TriagedFinding
    {
        public const string Category = "finding";

        public override FindingVerdictItem Item => File;
    }

    public sealed record NotFiled(FindingVerdictItem Item) : TriagedFinding
    {
        public override FindingVerdictItem Item { get; } = Item is FindingVerdictItem.File
            ? throw new ArgumentException("A finding to file needs its action.", nameof(Item))
            : Item;
    }
}
