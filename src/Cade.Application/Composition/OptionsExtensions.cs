using Cade.Domain.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cade.Application.Composition;

public static class OptionsExtensions
{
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
