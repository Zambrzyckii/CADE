using Cade.Adapters.Local.Harness;

namespace Cade.Tests.Adapters.Local;

public sealed class HarnessOptionsTests
{
    [Fact]
    public void Relative_harness_path_is_resolved_against_current_directory()
    {
        var options = new HarnessOptions { Path = "harness" };

        Assert.Equal("/repo/harness", options.ResolvePath("/repo"));
    }
}
