using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Cade.Panel.Hosting;
using Microsoft.AspNetCore.Builder;

namespace Cade.Tests.Support;

// The secrets file it names does not exist, so a consumer of the unkeyed secret store fails a test.
internal sealed class PanelFixture : IAsyncDisposable
{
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

    public static async Task<PanelFixture> StartAsync(CancellationToken ct)
    {
        var database = await PostgresTestDatabase.CreateAsync();
        var config = new TempDir();
        var port = FreePort();
        var app = PanelHost.Build([], new Dictionary<string, string?>
        {
            ["Cade:Postgres:ConnectionString"] = database.ConnectionString,
            ["Cade:Storage:SecretsFile"] = Path.Combine(config.Path, "secrets.env"),
            ["Cade:Kafka:BootstrapServers"] = "",
            ["Cade:Panel:Port"] = port.ToString(CultureInfo.InvariantCulture),
            ["Cade:Panel:ClientRoot"] = config.Path,
        });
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
