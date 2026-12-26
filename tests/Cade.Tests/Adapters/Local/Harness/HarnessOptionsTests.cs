using Cade.Adapters.Local.Harness;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class HarnessOptionsTests
{
    [Fact]
    public void Relative_harness_path_is_resolved_against_current_directory()
    {
        var options = new HarnessOptions { Path = "harness" };

        Assert.Equal("/repo/harness", HarnessLayout.ResolvePath(options, "/repo"));
    }

    [Fact]
    public void Path_must_not_be_empty_and_may_be_relative()
    {
        var validator = new HarnessOptionsValidator();

        var empty = validator.Validate(Options.DefaultName, new HarnessOptions { Path = " " });
        var relative = validator.Validate(Options.DefaultName, new HarnessOptions { Path = "harness" });

        Assert.Equal(["Cade:Harness:Path must not be empty."], empty.Failures);
        Assert.True(relative.Succeeded);
    }
}
