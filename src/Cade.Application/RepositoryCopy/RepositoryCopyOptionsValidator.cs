using Microsoft.Extensions.Options;

namespace Cade.Application.RepositoryCopy;

internal sealed class RepositoryCopyOptionsValidator : IValidateOptions<RepositoryCopyOptions>
{
    private const int MinimumPollSeconds = 30;
    private const int MaximumPollSeconds = 3600;

    public ValidateOptionsResult Validate(string? name, RepositoryCopyOptions options)
    {
        if (options.PollSeconds is 0 or (>= MinimumPollSeconds and <= MaximumPollSeconds))
        {
            return ValidateOptionsResult.Success;
        }

        return ValidateOptionsResult.Fail(
            $"{RepositoryCopyOptions.SectionName}:{nameof(RepositoryCopyOptions.PollSeconds)} must be 0 or "
            + $"from {MinimumPollSeconds} to {MaximumPollSeconds}.");
    }
}
