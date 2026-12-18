using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

// The options name of a profile is its section, so each message names the section of the profile it is about.
internal sealed class AgentProfileOptionsValidator : IValidateOptions<AgentProfileOptions>
{
    public ValidateOptionsResult Validate(string? name, AgentProfileOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Model))
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.Model)} must not be empty.");
        }

        if (options.MaxTurns < 1)
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.MaxTurns)} must be at least 1.");
        }

        if (options.MaxBudgetUsd is not > 0)
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.MaxBudgetUsd)} must be above 0.");
        }

        if (options.TimeoutSeconds < 1)
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.TimeoutSeconds)} must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
