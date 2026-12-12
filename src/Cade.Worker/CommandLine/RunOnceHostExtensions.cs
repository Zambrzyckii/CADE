using Cade.Domain.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.CommandLine;

internal static class RunOnceHostExtensions
{
    private const string LoggingSection = "Logging";
    private const string SettingsFile = "appsettings.json";

    public static HostApplicationBuilder AddRunOnceCommand(this HostApplicationBuilder builder, string[] args)
    {
        _ = RunOnceArguments.TryParse(args, out var arguments);
        string? configurationError = null;
        if (arguments is not null)
        {
            configurationError = AddConfigurationSources(builder);
        }

        builder.Services.AddSingleton(new CommandLineInput(arguments, configurationError));
        builder.Services.AddSingleton(new CommandOutput(Console.Out, Console.Error));
        builder.Services.AddSingleton<RunOnceCommand>();

        builder.Logging.AddConfiguration(builder.Configuration.GetSection(LoggingSection));
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
        builder.Services.AddSingleton<IHostLifetime, ConsoleLifetime>();
        return builder;
    }

    public static async Task<int> RunCommandAsync(this IHost host)
    {
        var output = host.Services.GetRequiredService<CommandOutput>();
        var input = host.Services.GetRequiredService<CommandLineInput>();
        if (input.Arguments is not { } arguments)
        {
            output.Error.WriteLine(RunOnceArguments.Usage);
            return (int)ExitCode.Usage;
        }

        if (input.ConfigurationError is { } configurationError)
        {
            output.Error.WriteLine(configurationError);
            return (int)ExitCode.Error;
        }

        if (RetiredConfigurationKeys.FindIn(host.Services.GetRequiredService<IConfiguration>()) is { } retired)
        {
            output.Error.WriteLine(retired);
            return (int)ExitCode.Error;
        }

        try
        {
            host.Services.GetService<IStartupValidator>()?.Validate();
            await host.StartAsync();
            var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
            var exitCode = await host.Services.GetRequiredService<RunOnceCommand>()
                .RunAsync(arguments, lifetime.ApplicationStopping);
            return (int)exitCode;
        }
        catch (OptionsValidationException exception)
        {
            output.Error.WriteLine(exception.Message);
            return (int)ExitCode.Error;
        }
        catch (AggregateException exception) when (exception.InnerExceptions.All(inner => inner is OptionsValidationException))
        {
            foreach (var inner in exception.InnerExceptions)
            {
                output.Error.WriteLine(inner.Message);
            }

            return (int)ExitCode.Error;
        }
        catch (Exception exception)
        {
            output.Error.WriteLine(exception.Message);
            if (exception is not CadeException)
            {
                Log.CommandFailed(host.Services.GetRequiredService<ILogger<RunOnceCommand>>(), exception);
            }

            return (int)ExitCode.Error;
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private static string? AddConfigurationSources(HostApplicationBuilder builder)
    {
        try
        {
            builder.Configuration.AddJsonFile(
                Path.Combine(builder.Environment.ContentRootPath, SettingsFile), optional: true, reloadOnChange: false);
        }
        catch (InvalidDataException exception)
        {
            return exception.InnerException is { } inner ? $"{exception.Message} {inner.Message}" : exception.Message;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }

        builder.Configuration.AddEnvironmentVariables();
        return null;
    }
}
