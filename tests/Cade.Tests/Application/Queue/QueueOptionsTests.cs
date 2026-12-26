using Cade.Application;
using Cade.Application.Queue;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Queue;

public sealed class QueueOptionsTests
{
    private static ServiceProvider Compose(params (string Key, string Value)[] values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(value => "Cade:Queue:" + value.Key, value => (string?)value.Value))
            .Build();
        return new ServiceCollection().AddLogging().AddCadeQueue(configuration).BuildServiceProvider();
    }

    private static OptionsValidationException Validate(params (string Key, string Value)[] values)
    {
        using var provider = Compose(values);
        return Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Fact]
    public void Defaults_are_valid()
    {
        using var provider = Compose();

        provider.GetRequiredService<IStartupValidator>().Validate();

        var options = provider.GetRequiredService<IOptions<QueueOptions>>().Value;
        Assert.Equal(
            (2, 60, 20, 30, 2, 60),
            (options.Concurrency, options.LeaseSeconds, options.RenewSeconds, options.ReaperPollSeconds, options.PollSeconds,
                options.MergePollSeconds));
    }

    [Fact]
    public void Renew_must_be_below_the_lease()
    {
        var error = Validate(("LeaseSeconds", "20"), ("RenewSeconds", "20"));

        Assert.Contains("Cade:Queue:RenewSeconds must be below LeaseSeconds.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Concurrency_must_be_at_least_one()
    {
        var error = Validate(("Concurrency", "0"));

        Assert.Contains("Cade:Queue:Concurrency must be at least 1.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("LeaseSeconds")]
    [InlineData("RenewSeconds")]
    [InlineData("ReaperPollSeconds")]
    [InlineData("PollSeconds")]
    [InlineData("MergePollSeconds")]
    public void Every_other_value_must_be_at_least_one(string key)
    {
        var error = Validate((key, "0"));

        Assert.Contains($"Cade:Queue:{key} must be at least 1.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_broken_rule_is_reported()
    {
        var options = new QueueOptions
        {
            Concurrency = 0,
            LeaseSeconds = 0,
            RenewSeconds = 0,
            ReaperPollSeconds = 0,
            PollSeconds = 0,
            MergePollSeconds = 0,
        };

        var result = new QueueOptionsValidator().Validate(Options.DefaultName, options);

        Assert.Equal(
            [
                "Cade:Queue:Concurrency must be at least 1.",
                "Cade:Queue:LeaseSeconds must be at least 1.",
                "Cade:Queue:RenewSeconds must be at least 1.",
                "Cade:Queue:ReaperPollSeconds must be at least 1.",
                "Cade:Queue:PollSeconds must be at least 1.",
                "Cade:Queue:MergePollSeconds must be at least 1.",
                "Cade:Queue:RenewSeconds must be below LeaseSeconds.",
            ],
            result.Failures);
    }
}
