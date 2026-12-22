using Microsoft.Extensions.Options;

namespace Cade.Application.Delivery;

internal sealed class DeliveryOptionsValidator : IValidateOptions<DeliveryOptions>
{
    public ValidateOptionsResult Validate(string? name, DeliveryOptions options) =>
        options.ExternalReviewWindowMinutes >= 1
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{DeliveryOptions.SectionName}:{nameof(DeliveryOptions.ExternalReviewWindowMinutes)} must be at least 1.");
}
