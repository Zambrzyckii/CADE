using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Microsoft.Extensions.Options;

namespace Cade.Application.Intake;

internal sealed class IntakeOptionsValidator : IValidateOptions<IntakeOptions>
{
    private const int MinimumPollSeconds = 30;

    public ValidateOptionsResult Validate(string? name, IntakeOptions options)
    {
        var failures = new List<string>();
        if (options.PollSeconds < MinimumPollSeconds)
        {
            failures.Add(
                $"{IntakeOptions.SectionName}:{nameof(IntakeOptions.PollSeconds)} must be at least {MinimumPollSeconds}.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var configured in options.Repositories)
        {
            Check(() => RepositoryId.Parse(configured.Repository), failures);
            Check(() => BranchName.Parse(configured.BaseBranch), failures);
            if (!seen.Add(configured.Repository))
            {
                failures.Add(
                    $"{IntakeOptions.SectionName}:{nameof(IntakeOptions.Repositories)} lists {configured.Repository} twice.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Check(Action parse, List<string> failures)
    {
        try
        {
            parse();
        }
        catch (InvalidInputException exception)
        {
            failures.Add(exception.Message);
        }
    }
}
