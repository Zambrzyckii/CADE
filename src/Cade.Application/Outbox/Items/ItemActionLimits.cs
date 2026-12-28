namespace Cade.Application.Outbox.Items;

public static class ItemActionLimits
{
    public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(10);
}
