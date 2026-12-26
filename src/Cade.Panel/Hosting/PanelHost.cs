using System.Net;
using Cade.Application.Ports.Panel;
using Cade.Domain.Errors;
using Cade.Panel.Api;
using Cade.Panel.Api.Runs;
using Cade.Panel.Security;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Hosting;

public static class PanelHost
{
    /// <summary>
    /// The exit code of a start that failed for a reason the owner can fix, which is a value, a file or a port that is taken.
    /// The worker uses the same code.
    /// </summary>
    public const int StartFailed = 3;

    private const string LoggingSection = "Logging";
    private const string SettingsFile = "panelsettings.json";
    private const string DefaultClientFolder = "wwwroot";
    private const string HostLogCategory = "Microsoft.Extensions.Hosting.Internal.Host";

    /// <summary>
    /// The log of the host is cut to Critical, because it prints a failed start with its stack before Program.cs prints one line.
    /// PreferHostingUrls is false, because the settings urls and preferHostingUrls together would replace the loopback address.
    /// </summary>
    public static WebApplication Build(string[] args, IReadOnlyDictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(
            new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        AddSettingsFile(builder.Configuration);
        builder.Configuration
            .AddEnvironmentVariables()
            .AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        builder.Logging.AddConfiguration(builder.Configuration.GetSection(LoggingSection));
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Logging.AddFilter(HostLogCategory, LogLevel.Critical);
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(
            IPAddress.Loopback, kestrel.ApplicationServices.GetRequiredService<IOptions<PanelOptions>>().Value.Port));

        builder.WebHost.PreferHostingUrls(false);
        builder.Services.AddRoutingCore();
        builder.Services.AddSignalR();
        builder.Services.AddPanel(builder.Configuration);

        var app = builder.Build();
        UsePipeline(app);
        return app;
    }

    /// <summary>
    /// Validates every options section before the first request.
    /// Resolving <see cref="IPanelQueries"/> builds the data source, which is why its result is unused.
    /// An invalid value or a missing password file then ends the start with its message alone.
    /// </summary>
    public static void CheckStart(WebApplication app)
    {
        app.Services.GetService<IStartupValidator>()?.Validate();
        app.Services.GetRequiredService<IPanelQueries>();
    }

    private static void AddSettingsFile(ConfigurationManager configuration)
    {
        try
        {
            configuration.AddJsonFile(
                Path.Combine(AppContext.BaseDirectory, SettingsFile), optional: true, reloadOnChange: false);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            var message = exception.InnerException is { } inner ? $"{exception.Message} {inner.Message}" : exception.Message;
            throw new InvalidInputException(message, exception);
        }
    }

    /// <summary>
    /// The policy is set on every answer, also on a failed one, and both checks run before anything answers.
    /// UseEndpoints is called before the index page is added, so that the routes answer first.
    /// </summary>
    private static void UsePipeline(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<PanelOptions>>().Value;
        var clientRoot = Path.Combine(
            AppContext.BaseDirectory, options.ClientRoot.Length > 0 ? options.ClientRoot : DefaultClientFolder);

        app.UseMiddleware<ContentSecurityPolicy>();
        app.UseMiddleware<FailureAnswer>();
        app.UseMiddleware<LoopbackHostCheck>();
        app.UseMiddleware<SameOriginCheck>();
        UseClientFiles(app, clientRoot);
        app.UseRouting();
        app.MapGet("/api/health", () => "ok");
        app.MapPanelApi();
        app.MapHub<RunEventsHub>("/hub/runs");

        app.UseEndpoints(_ => { });
        app.UseMiddleware<IndexPage>(clientRoot);
    }

    private static void UseClientFiles(WebApplication app, string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        var files = new PhysicalFileProvider(root);
        Func<HttpContext, bool> isNotIndexFile = context => !IndexPage.IsIndexFile(files, context.Request.Path);
        Action<IApplicationBuilder> serveFiles = branch => branch.UseStaticFiles(new StaticFileOptions { FileProvider = files });

        app.UseWhen(isNotIndexFile, serveFiles);
    }
}
