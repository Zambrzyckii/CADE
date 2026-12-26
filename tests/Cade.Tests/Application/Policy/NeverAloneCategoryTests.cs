using Cade.Application.Policy;

namespace Cade.Tests.Application.Policy;

public sealed class NeverAloneCategoryTests
{
    [Fact]
    public void Categories_follow_the_design_order()
    {
        Assert.Equal(
            [
                "workflows-or-ci", "dependencies", "migrations", "auth-or-secrets",
                "deleted-files-or-public-api", "weakened-tests", "specification", "harness"
            ],
            NeverAloneCategory.All);
    }

    [Fact]
    public void Only_path_categories_are_configurable()
    {
        Assert.Equal(
            NeverAloneCategory.All.Where(
                name => name is not (NeverAloneCategory.WeakenedTests or NeverAloneCategory.Specification)),
            NeverAloneCategory.Configurable);
        Assert.Equal(6, NeverAloneCategory.Configurable.Count);
    }
}
