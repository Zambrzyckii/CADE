namespace Cade.Domain.Tasks.SpecReading;

internal sealed record InvalidReading(IReadOnlyList<string> Problems) : Reading;
