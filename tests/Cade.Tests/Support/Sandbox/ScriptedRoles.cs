using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;

namespace Cade.Tests.Support.Sandbox;

// The runs that neither change code nor review it, told apart as fake-claude.sh does.
internal static class ScriptedRoles
{
    public const string Plan = "plan";

    public static string? ScenarioFor(SandboxSpec spec) => KindOf(spec) == Plan ? Plan : null;

    public static string? KindOf(SandboxSpec spec) =>
        spec.Command.Environment.GetValueOrDefault(SandboxLayout.RunKindVariable);
}
