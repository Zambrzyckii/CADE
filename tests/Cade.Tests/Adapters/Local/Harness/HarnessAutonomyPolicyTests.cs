using Cade.Adapters.Local.Harness;
using Cade.Application.Policy;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class HarnessAutonomyPolicyTests
{
    public static TheoryData<string> Categories => [.. NeverAloneCategory.All, "docs", "code"];

    [Theory]
    [MemberData(nameof(Categories))]
    public void Every_category_is_ask(string category)
    {
        var policy = new HarnessAutonomyPolicy();

        Assert.Equal(AutonomyLevel.Ask, policy.LevelFor(RepositoryId.Parse("test/sample"), AutonomyAction.Merge, category));
    }
}
