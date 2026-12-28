using Cade.Application.RepositoryCopy;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.RepositoryCopy;

public sealed class RepositoryCopyOptionsTests
{
    private static ValidateOptionsResult Validate(int seconds) =>
        new RepositoryCopyOptionsValidator().Validate(Options.DefaultName, new RepositoryCopyOptions { PollSeconds = seconds });

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(3600)]
    public void Zero_and_thirty_to_an_hour_are_valid(int seconds) => Assert.True(Validate(seconds).Succeeded);

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(29)]
    [InlineData(3601)]
    public void Any_other_number_is_refused(int seconds)
    {
        var result = Validate(seconds);

        Assert.True(result.Failed);
        Assert.Equal(["Cade:RepositoryCopy:PollSeconds must be 0 or from 30 to 3600."], result.Failures);
    }
}
