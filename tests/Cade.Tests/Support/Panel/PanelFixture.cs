using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Cade.Application.Ports.Panel;
using Cade.Panel.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Support.Panel;

internal sealed class PanelFixture : IAsyncDisposable
{
    public const string Script = "console.log('cade');";

    private readonly PostgresTestDatabase _database;
    private readonly TempDir _config;
    private readonly WebApplication _app;

    private PanelFixture(PostgresTestDatabase database, TempDir config, WebApplication app, int port)
    {
        _database = database;
        _config = config;
        _app = app;
        Port = port;
        Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    public int Port { get; }

    public HttpClient Client { get; }

    public string ClientRoot => _config.Path;

    public PostgresTestDatabase Database => _database;

    /// <summary>
    /// The file of the entry Cade:Storage:SecretsFile does not exist, so a start that reads it fails.
    /// If the start followed the entries urls and preferHostingUrls, the listener would leave the port of <see cref="Client"/>.
    /// </summary>
    public static async Task<PanelFixture> StartAsync(CancellationToken ct)
    {
        var database = await PostgresTestDatabase.CreateAsync();
        var config = new TempDir();
        var port = FreePort();
        await File.WriteAllTextAsync(
            Path.Combine(config.Path, "index.html"),
            """<app-root ngCspNonce="CADE_NONCE"></app-root><script src="main.js"></script>""",
            ct);
        await File.WriteAllTextAsync(Path.Combine(config.Path, "main.js"), Script, ct);
        var app = PanelHost.Build([], new Dictionary<string, string?>
        {
            ["Cade:Postgres:ConnectionString"] = database.ConnectionString,
            ["Cade:Storage:SecretsFile"] = Path.Combine(config.Path, "secrets.env"),
            ["Cade:Kafka:BootstrapServers"] = "",
            ["Cade:Panel:Port"] = port.ToString(CultureInfo.InvariantCulture),
            ["Cade:Panel:ClientRoot"] = config.Path,
            ["urls"] = "http://127.0.0.1:0",
            ["preferHostingUrls"] = "true",
        });
        app.Services.GetRequiredService<IPanelQueries>();
        await app.StartAsync(ct);
        return new PanelFixture(database, config, app, port);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
        _config.Dispose();
        await _database.DisposeAsync();
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
