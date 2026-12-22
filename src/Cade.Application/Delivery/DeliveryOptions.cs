namespace Cade.Application.Delivery;

public sealed class DeliveryOptions
{
    public const string SectionName = "Cade:Delivery";

    public int ExternalReviewWindowMinutes { get; set; } = 15;
}
