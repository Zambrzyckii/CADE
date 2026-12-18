using Cade.Domain.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cade.Application.Composition;

public static class OptionsExtensions
{
    // Binds TOptions to the section, validates it with TValidator and validates it once more when the host starts. A named
    // registration uses the section as the options name, so that one options class can serve several sections.
    public static IServiceCollection AddValidatedOptions<TOptions, TValidator>(
        this IServiceCollection services, IConfiguration configuration, string section, bool named = false)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        var name = named ? section : Options.DefaultName;
        var values = configuration.GetSection(section);
        services.AddOptions<TOptions>(name)
            .Configure(options => Bind(values, options, section))
            .ValidateOnStart();
        services.AddSingleton<IOptionsChangeTokenSource<TOptions>>(new ConfigurationChangeTokenSource<TOptions>(name, values));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TOptions>, TValidator>());
        return services;
    }

    // The one place where a configuration binder failure becomes a CADE exception. The binder runs when the options are
    // first read, which ValidateOnStart does before the host starts, and it reports a value it cannot convert to the type
    // of its option as InvalidOperationException.
    private static void Bind(IConfiguration values, object options, string section)
    {
        try
        {
            values.Bind(options);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidInputException($"{exception.Message} {section} cannot be read.", exception);
        }
    }
}
