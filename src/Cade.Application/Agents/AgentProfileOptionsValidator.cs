using Cade.Application.Agents.RoleSettings;
using Microsoft.Extensions.Options;

namespace Cade.Application.Agents;

internal sealed class AgentProfileOptionsValidator : IValidateOptions<AgentProfileOptions>
{
    public ValidateOptionsResult Validate(string? name, AgentProfileOptions options)
    {
        var broken = RoleValueChecks.BrokenBy(RoleValues.From(options));
        var failures = broken.Select(value => $"{name}:{value.Key} {value.Rule}.").ToList();

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
