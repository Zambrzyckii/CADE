using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

/// <summary>The options name of a profile is its section, so each message names that section.</summary>
internal sealed class AgentProfileOptionsValidator : IValidateOptions<AgentProfileOptions>
{
    /// <summary>
    /// Claude Code ignores a level it does not know and runs with its default, so a typing error would stay unseen.
    /// </summary>
    private static readonly string[] EffortLevels = ["low", "medium", "high", "xhigh", "max"];

    public ValidateOptionsResult Validate(string? name, AgentProfileOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Model))
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.Model)} must not be empty.");
        }

        if (!EffortLevels.Contains(options.Effort, StringComparer.Ordinal))
        {
            failures.Add($"{name}:{nameof(AgentProfileOptions.Effort)} must be one of {string.Join(", ", EffortLevels)}.");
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
