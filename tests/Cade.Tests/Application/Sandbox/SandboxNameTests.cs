using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Sandbox;

public sealed class SandboxNameTests
{
    [Fact]
    public void Name_is_cade_run_and_the_run_id()
    {
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

        var name = SandboxName.For(run);

        Assert.Equal("cade-run-t1-20261210080910", name.Value);
        Assert.Equal("cade-run-t1-20261210080910", name.ToString());
        Assert.StartsWith(RunResources.Prefix, name.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Sidecar_name_extends_the_run_name()
    {
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

        var name = SandboxName.ForSidecar(run, "postgres");

        Assert.Equal("cade-run-t1-20261210080910-sidecar-postgres", name.Value);
        Assert.StartsWith(SandboxName.For(run).Value, name.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_name_extends_the_run_name()
    {
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

        var name = SandboxName.ForCheck(run, "backend-tests");

        Assert.Equal("cade-run-t1-20261210080910-check-backend-tests", name.Value);
        Assert.StartsWith(SandboxName.For(run).Value, name.Value, StringComparison.Ordinal);
    }
}
