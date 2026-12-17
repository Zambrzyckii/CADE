using Cade.Domain.Errors;
using Microsoft.Extensions.Options;

namespace Cade.Application.Sandbox;

internal sealed class SandboxOptionsValidator : IValidateOptions<SandboxOptions>
{
    public ValidateOptionsResult Validate(string? name, SandboxOptions options)
    {
        var failures = new List<string>();
        if (!IsImageReference(options.Image))
        {
            failures.Add($"{SandboxOptions.SectionName}:{nameof(SandboxOptions.Image)} must be a valid image reference.");
        }

        if (options.MemoryBytes is not > 0)
        {
            failures.Add($"{SandboxOptions.SectionName}:{nameof(SandboxOptions.MemoryBytes)} must be above 0.");
        }

        if (options.Cpus is not > 0)
        {
            failures.Add($"{SandboxOptions.SectionName}:{nameof(SandboxOptions.Cpus)} must be above 0.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsImageReference(string value)
    {
        try
        {
            ImageReference.Parse(value);
            return true;
        }
        catch (InvalidInputException)
        {
            return false;
        }
    }
}
