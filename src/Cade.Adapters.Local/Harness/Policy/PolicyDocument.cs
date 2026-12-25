using System.Text.Json.Serialization;

namespace Cade.Adapters.Local.Harness.Policy;

internal sealed class PolicyDocument
{
    public List<NeverAloneDocument> NeverAlone { get; init; } = [];

    public List<RoutineDocument> Routine { get; init; } = [];

    public required string DefaultCategory { get; init; }

    public List<long> ExternalReviewers { get; init; } = [];

    [JsonConverter(typeof(SelfStartConverter))]
    public SelfStartDocument? SelfStart { get; init; }
}
