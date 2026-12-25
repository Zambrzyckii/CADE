using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Cade.Tests.Support;

/// <summary>
/// Octokit sends every request for a base address other than github.com under /api/v3/, so the stub strips that prefix.
/// A route is registered with the path after the prefix, such as /user.
/// </summary>
public sealed class StubGitHubServer : IAsyncDisposable
{
    private const string ApiPrefix = "/api/v3";
    private const string NotFound = """{"message":"Not Found"}""";

    private readonly HttpListener _listener;
    private readonly Task _serving;
    private readonly ConcurrentDictionary<(string Method, string Path), (int Status, string Json)> _routes = new();
    private readonly List<StubRequest> _requests = [];

    private StubGitHubServer(HttpListener listener, Uri baseAddress)
    {
        _listener = listener;
        BaseAddress = baseAddress;
        _serving = Task.Run(ServeAsync);
    }

    public Uri BaseAddress { get; }

    public IReadOnlyList<StubRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    public static StubGitHubServer Start()
    {
        while (true)
        {
            var address = new Uri($"http://127.0.0.1:{FreePort()}/");
            var listener = new HttpListener();
            listener.Prefixes.Add(address.ToString());
            try
            {
                listener.Start();
            }
            catch (HttpListenerException)
            {
                listener.Close();
                continue;
            }

            return new StubGitHubServer(listener, address);
        }
    }

    public void Answer(string method, string path, int status, string json) => _routes[(method, path)] = (status, json);

    public async ValueTask DisposeAsync()
    {
        _listener.Close();
        await _serving;
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            try
            {
                await AnswerAsync(context);
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or IOException)
            {
                return;
            }
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var raw = request.RawUrl ?? "/";
        var split = raw.IndexOf('?', StringComparison.Ordinal);
        var path = Uri.UnescapeDataString(split < 0 ? raw : raw[..split]);
        var query = split < 0 ? "" : raw[(split + 1)..];
        string body;
        using (var reader = new StreamReader(request.InputStream, Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync();
        }

        var inApi = path.StartsWith(ApiPrefix + "/", StringComparison.Ordinal);
        var apiPath = inApi ? path[ApiPrefix.Length..] : path;
        lock (_requests)
        {
            _requests.Add(new StubRequest(request.HttpMethod, apiPath, query, request.Headers["Authorization"], body));
        }

        var (status, json) = inApi && _routes.TryGetValue((request.HttpMethod, apiPath), out var route) ? route : (404, NotFound);
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
    }
}

/// <summary>
/// Path is the path after the prefix /api/v3, such as /user.
/// Query is the raw query string without the question mark.
/// </summary>
public sealed record StubRequest(string Method, string Path, string Query, string? Authorization, string Body);
