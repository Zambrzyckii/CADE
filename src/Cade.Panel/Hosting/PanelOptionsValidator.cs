using Microsoft.Extensions.Options;

namespace Cade.Panel.Hosting;

internal sealed class PanelOptionsValidator : IValidateOptions<PanelOptions>
{
    private const int FirstUnprivilegedPort = 1024;
    private const int LastPort = 65535;

    public ValidateOptionsResult Validate(string? name, PanelOptions options)
    {
        var failures = new List<string>();
        if (options.Port is < FirstUnprivilegedPort or > LastPort)
        {
            failures.Add(
                $"{PanelOptions.SectionName}:{nameof(options.Port)} must be from {FirstUnprivilegedPort} to {LastPort}.");
        }

        if (options.NightRunLimitSeconds <= 0)
        {
            failures.Add($"{PanelOptions.SectionName}:{nameof(options.NightRunLimitSeconds)} must be above 0.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
