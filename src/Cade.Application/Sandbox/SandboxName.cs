using Cade.Domain.Runs;

namespace Cade.Application.Sandbox;

public sealed record SandboxName
{
    public const string Prefix = "cade-run-";

    private SandboxName(string value) => Value = value;

    public string Value { get; }

    public static SandboxName For(RunId run) => new(Prefix + run.Value);

    public static SandboxName ForSidecar(RunId run, string sidecar) => new($"{Prefix}{run.Value}-sidecar-{sidecar}");

    public static SandboxName ForCheck(RunId run, string check) => new($"{Prefix}{run.Value}-check-{check}");

    public override string ToString() => Value;
}
