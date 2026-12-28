using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Domain.Runs.Record;

public sealed class RunResultTests
{
    private static RunResult With(params string[] errors) =>
        new(RunOutcome.OrchestratorError, errors, DateTimeOffset.UnixEpoch, TimeSpan.Zero, null);

    [Fact]
    public void No_errors_give_null() => Assert.Null(With().Error);

    [Fact]
    public void One_error_is_unchanged() => Assert.Equal("failed.", With("failed.").Error);

    [Fact]
    public void Two_errors_are_joined_with_Also() => Assert.Equal("first. Also second", With("first", "second").Error);

    [Fact]
    public void A_trailing_period_is_dropped_before_Also() =>
        Assert.Equal("first. Also second.", With("first.", "second.").Error);

    [Fact]
    public void Three_errors_are_joined_in_order() => Assert.Equal("a. Also b. Also c", With("a", "b", "c").Error);
}
