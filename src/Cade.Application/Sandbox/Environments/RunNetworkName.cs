using Cade.Domain.Runs;

namespace Cade.Application.Sandbox.Environments;

public sealed record RunNetworkName
{
    private RunNetworkName(string value) => Value = value;

    public string Value { get; }

    public static RunNetworkName For(RunId run) => new(RunResources.Prefix + run.Value);

    public override string ToString() => Value;
}
