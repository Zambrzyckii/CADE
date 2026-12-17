using Microsoft.Extensions.Options;

namespace Cade.Adapters.Docker;

internal sealed class DockerSandboxOptionsValidator : IValidateOptions<DockerSandboxOptions>
{
    public ValidateOptionsResult Validate(string? name, DockerSandboxOptions options)
    {
        var failures = new List<string>();
        if (!IsHttpUrl(options.ProxyUrl))
        {
            failures.Add(
                $"{DockerSandboxOptions.SectionName}:{nameof(DockerSandboxOptions.ProxyUrl)} must be an absolute http URL.");
        }

        if (string.IsNullOrWhiteSpace(options.ProxyContainer))
        {
            failures.Add($"{DockerSandboxOptions.SectionName}:{nameof(DockerSandboxOptions.ProxyContainer)} must not be empty.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp;
}
