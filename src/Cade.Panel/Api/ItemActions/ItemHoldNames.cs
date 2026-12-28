using Cade.Domain;

namespace Cade.Panel.Api.ItemActions;

internal static class ItemHoldNames
{
    private static readonly EnumNames<ItemHold> Table = new(new Dictionary<ItemHold, string>
    {
        [ItemHold.CadeWorks] = "cade_works",
        [ItemHold.OtherAccount] = "other_account",
        [ItemHold.Draft] = "draft",
        [ItemHold.ChecksFailed] = "checks_failed",
        [ItemHold.ChecksRunning] = "checks_running",
        [ItemHold.ChecksNotRead] = "checks_not_read",
        [ItemHold.Labelled] = "labelled",
    });

    public static string Name(ItemHold hold) => Table.Name(hold);
}
