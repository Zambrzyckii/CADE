using Cade.Domain.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cade.Application.Composition;

public static class OptionsExtensions
{
    /// <summary>With named the section is also the options name, so that one options class can serve several sections.</summary>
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

    /// <summary>
    /// The one place where a failure of the configuration binder becomes a CADE exception.
    /// The binder reports a value it cannot convert as <see cref="InvalidOperationException"/>, when the options are first read.
    /// </summary>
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
