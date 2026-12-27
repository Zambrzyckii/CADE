namespace Cade.Panel.Api.Statistics;

// One hour of today, or one day of the week and the month. From is the start of the slot.
internal sealed record SlotDto(DateTimeOffset From, decimal CostUsd, int WentWell, int WentWrong);
