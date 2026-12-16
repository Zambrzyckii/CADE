using Cade.Domain.Runs;

namespace Cade.Application.Sandbox;

public sealed record SandboxName
{
    private SandboxName(string value) => Value = value;

    public string Value { get; }

    public static SandboxName For(RunId run) => new(RunResources.Prefix + run.Value);

    public static SandboxName ForSidecar(RunId run, string sidecar) => new($"{RunResources.Prefix}{run.Value}-sidecar-{sidecar}");

    public static SandboxName ForCheck(RunId run, string check) => new($"{RunResources.Prefix}{run.Value}-check-{check}");

    public override string ToString() => Value;
}
