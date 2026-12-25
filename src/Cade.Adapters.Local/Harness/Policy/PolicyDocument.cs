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

internal sealed class NeverAloneDocument
{
    public required string Category { get; init; }

    public List<string> Paths { get; init; } = [];
}

internal sealed class RoutineDocument
{
    public required string Name { get; init; }

    public List<string> OnlyPaths { get; init; } = [];

    public List<string> Kinds { get; init; } = [];

    public List<string> Labels { get; init; } = [];

    public int? MaxLines { get; init; }
}
