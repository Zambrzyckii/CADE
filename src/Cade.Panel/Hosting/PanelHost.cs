using System.Net;
using Cade.Panel.Security;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Hosting;

public static class PanelHost
{
    private const string LoggingSection = "Logging";
    private const string SettingsFile = "panelsettings.json";
    private const string DefaultClientFolder = "wwwroot";

    // Builds the whole application. Settings win over panelsettings.json and the environment, for a test.
    public static WebApplication Build(string[] args, IReadOnlyDictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(
            new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, SettingsFile), optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        builder.Logging.AddConfiguration(builder.Configuration.GetSection(LoggingSection));
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(
            IPAddress.Loopback, kestrel.ApplicationServices.GetRequiredService<IOptions<PanelOptions>>().Value.Port));

        // Without this the settings urls and preferHostingUrls together replace the loopback address.
        builder.WebHost.PreferHostingUrls(false);
        builder.Services.AddRoutingCore();
        builder.Services.AddSignalR();
        builder.Services.AddPanel(builder.Configuration);

        var app = builder.Build();
        UsePipeline(app);
        return app;
    }

    // The order is the guard. The policy is set on every answer, and both checks run before anything answers.
    private static void UsePipeline(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<PanelOptions>>().Value;
        var clientRoot = Path.Combine(
            AppContext.BaseDirectory, options.ClientRoot.Length > 0 ? options.ClientRoot : DefaultClientFolder);

        app.UseMiddleware<ContentSecurityPolicy>();
        app.UseMiddleware<LoopbackHostCheck>();
        app.UseMiddleware<SameOriginCheck>();
        UseClientFiles(app, clientRoot);
        app.UseRouting();
        app.MapGet("/api/health", () => "ok");

        // Called here, so that the routes answer before the index page does.
        app.UseEndpoints(_ => { });
        app.UseMiddleware<IndexPage>(clientRoot);
    }

    // PhysicalFileProvider refuses a folder that does not exist, so a client that is first built later needs a restart.
    private static void UseClientFiles(WebApplication app, string root)
    {
        if (!Directory.Exists(root))
        {
            return;
        }

        var files = new PhysicalFileProvider(root);
        app.UseWhen(
            context => !IndexPage.IsIndexFile(files, context.Request.Path),
            branch => branch.UseStaticFiles(new StaticFileOptions { FileProvider = files }));
    }
}
