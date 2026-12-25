using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Worker.CommandLine;
using Cade.Worker.Commands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting;

internal static class CommandHostExtensions
{
    private const string LoggingSection = "Logging";
    private const string SettingsFile = "appsettings.json";

    public static HostApplicationBuilder AddCommand(this HostApplicationBuilder builder, string[] args)
    {
        _ = CommandArguments.TryParse(args, out var arguments);
        string? configurationError = null;
        if (arguments is not null)
        {
            configurationError = AddConfigurationSources(builder);
        }

        builder.Services.AddSingleton(new ParsedCommandLine(arguments, configurationError));
        builder.Services.AddSingleton(new CommandOutput(Console.Out, Console.Error));
        builder.Services.AddSingleton<WorkerCommand>();
        builder.Services.AddSingleton<EnqueueCommand>();
        builder.Services.AddSingleton<RetryCommand>();
        if (arguments is WorkerArguments)
        {
            builder.Services.AddWorkerLoops(builder.Configuration);
        }

        builder.Logging.AddConfiguration(builder.Configuration.GetSection(LoggingSection));
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
        builder.Services.AddSingleton<IHostLifetime, ConsoleLifetime>();
        return builder;
    }

    public static async Task<int> RunCommandAsync(this IHost host)
    {
        var output = host.Services.GetRequiredService<CommandOutput>();
        var input = host.Services.GetRequiredService<ParsedCommandLine>();
        if (input.Arguments is not { } arguments)
        {
            output.Error.WriteLine(CommandArguments.Usage);
            return (int)ExitCode.Usage;
        }

        if (input.ConfigurationError is { } configurationError)
        {
            output.Error.WriteLine(configurationError);
            return (int)ExitCode.Error;
        }

        var retired = RetiredConfigurationKeys.FindIn(host.Services.GetRequiredService<IConfiguration>());
        if (retired.Count > 0)
        {
            foreach (var message in retired)
            {
                output.Error.WriteLine(message);
            }

            return (int)ExitCode.Error;
        }

        try
        {
            host.Services.GetService<IStartupValidator>()?.Validate();
            if (arguments is WorkerArguments && !await MigrateAsync(host))
            {
                return (int)ExitCode.Success;
            }

            await host.StartAsync();
            var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
            var exitCode = arguments switch
            {
                WorkerArguments => await host.Services.GetRequiredService<WorkerCommand>().RunAsync(),
                EnqueueArguments enqueue => await host.Services.GetRequiredService<EnqueueCommand>().RunAsync(enqueue, stopping),
                RetryArguments retry => await host.Services.GetRequiredService<RetryCommand>().RunAsync(retry, stopping),
                _ => throw new InvalidOperationException($"Unknown command {arguments.GetType().Name}."),
            };
            return (int)exitCode;
        }
        catch (Exception exception)
        {
            return (int)ReportFailure(host, exception);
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

    private static async Task<bool> MigrateAsync(IHost host)
    {
        using var signals = new ShutdownSignals();
        try
        {
            await host.Services.GetRequiredService<ISchemaMigrator>().MigrateAsync(signals.Token);
            signals.Token.ThrowIfCancellationRequested();
            return true;
        }
        catch (OperationCanceledException) when (signals.Token.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Prints only the message of an options failure, one line for each failed option, because the operator fixes that value.
    /// Logs the stack as well for any other exception that is no <see cref="CadeException"/>, because that one is a bug.
    /// </summary>
    private static ExitCode ReportFailure(IHost host, Exception exception)
    {
        var output = host.Services.GetRequiredService<CommandOutput>();
        if (exception is AggregateException aggregate
            && aggregate.InnerExceptions.All(inner => inner is OptionsValidationException))
        {
            foreach (var inner in aggregate.InnerExceptions)
            {
                output.Error.WriteLine(inner.Message);
            }

            return ExitCode.Error;
        }

        output.Error.WriteLine(exception.Message);
        if (exception is not (CadeException or OptionsValidationException))
        {
            Commands.Log.CommandFailed(host.Services.GetRequiredService<ILogger<WorkerCommand>>(), exception);
        }

        return ExitCode.Error;
    }
}
