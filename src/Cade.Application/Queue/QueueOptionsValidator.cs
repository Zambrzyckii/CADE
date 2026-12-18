using Microsoft.Extensions.Options;

namespace Cade.Application.Queue;

internal sealed class QueueOptionsValidator : IValidateOptions<QueueOptions>
{
    public ValidateOptionsResult Validate(string? name, QueueOptions options)
    {
        var failures = new List<string>();
        AtLeastOne(options.Concurrency, nameof(QueueOptions.Concurrency), failures);
        AtLeastOne(options.LeaseSeconds, nameof(QueueOptions.LeaseSeconds), failures);
        AtLeastOne(options.RenewSeconds, nameof(QueueOptions.RenewSeconds), failures);
        AtLeastOne(options.ReaperPollSeconds, nameof(QueueOptions.ReaperPollSeconds), failures);
        AtLeastOne(options.PollSeconds, nameof(QueueOptions.PollSeconds), failures);
        AtLeastOne(options.MergePollSeconds, nameof(QueueOptions.MergePollSeconds), failures);
        if (options.RenewSeconds >= options.LeaseSeconds)
        {
            failures.Add(
                $"{QueueOptions.SectionName}:{nameof(options.RenewSeconds)} must be below {nameof(options.LeaseSeconds)}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void AtLeastOne(int value, string key, List<string> failures)
    {
        if (value < 1)
        {
            failures.Add($"{QueueOptions.SectionName}:{key} must be at least 1.");
        }
    }
}
