using System.Net;

namespace Cade.Tests.Panel.Hosting;

[Trait("Category", "Postgres")]
public sealed class PanelHostTests
{
    [Theory]
    [InlineData("127.0.0.1", 200)]
    [InlineData("localhost", 200)]
    [InlineData("evil.example", 403)]
    [InlineData("127.0.0.1.evil.example", 403)]
    public async Task A_foreign_host_is_refused(string host, int status)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var response = await SendAsync(panel, HttpMethod.Get, "/api/health", host, origin: null, ct);

        Assert.Equal(status, (int)response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/hub/runs/negotiate", null, 403)]
    [InlineData("GET", "/HUB/runs/negotiate", null, 403)]
    [InlineData("POST", "/hub/runs/negotiate", "http://evil.example", 403)]
    [InlineData("POST", "/api/health", null, 403)]
    [InlineData("GET", "/api/health", null, 200)]
    public async Task The_hub_and_a_write_need_the_own_origin(string method, string path, string? origin, int status)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var response = await SendAsync(panel, new HttpMethod(method), path, "127.0.0.1", origin, ct);
        using var own = await SendAsync(
            panel, HttpMethod.Post, "/hub/runs/negotiate", "127.0.0.1", $"http://127.0.0.1:{panel.Port}", ct);

        Assert.Equal(status, (int)response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, own.StatusCode);
    }

    // A folder in the place of index.html makes the reading of the page throw, so the last request fails.
    [Fact]
    public async Task Every_answer_carries_the_policy()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var health = await SendAsync(panel, HttpMethod.Get, "/api/health", "127.0.0.1", origin: null, ct);
        using var page = await SendAsync(panel, HttpMethod.Get, "/", "127.0.0.1", origin: null, ct);
        using var named = await SendAsync(panel, HttpMethod.Get, "/index.html", "127.0.0.1", origin: null, ct);
        using var script = await SendAsync(panel, HttpMethod.Get, "/main.js", "127.0.0.1", origin: null, ct);
        using var refused = await SendAsync(panel, HttpMethod.Get, "/api/health", "evil.example", origin: null, ct);
        using var refusedScript = await SendAsync(panel, HttpMethod.Get, "/main.js", "evil.example", origin: null, ct);

        var index = Path.Combine(panel.ClientRoot, "index.html");
        File.Delete(index);
        Directory.CreateDirectory(index);
        using var failed = await SendAsync(panel, HttpMethod.Get, "/", "127.0.0.1", origin: null, ct);

        Assert.All(new[] { health, page, named, script, refused, refusedScript, failed }, response =>
        {
            Assert.Contains("frame-ancestors 'none'", PolicyOf(response), StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe", PolicyOf(response), StringComparison.Ordinal);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
            Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        });
        Assert.NotEqual(NonceOf(PolicyOf(health)), NonceOf(PolicyOf(page)));
        Assert.DoesNotContain("ws://", PolicyOf(refused), StringComparison.Ordinal);

        foreach (var served in new[] { page, named })
        {
            var html = await served.Content.ReadAsStringAsync(ct);
            Assert.Contains($"ngCspNonce=\"{NonceOf(PolicyOf(served))}\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("CADE_NONCE", html, StringComparison.Ordinal);
        }

        Assert.Equal(PanelFixture.Script, await script.Content.ReadAsStringAsync(ct));
        Assert.Equal(HttpStatusCode.Forbidden, refusedScript.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal("The panel could not answer the request.", await failed.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task The_policy_has_exactly_this_value()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var response = await SendAsync(panel, HttpMethod.Get, "/api/health", "127.0.0.1", origin: null, ct);

        var policy = PolicyOf(response);
        var expected =
            $"default-src 'none'; script-src 'self'; style-src 'self' 'nonce-{NonceOf(policy)}'; img-src 'self' blob:; "
            + $"font-src 'self'; connect-src 'self' ws://127.0.0.1:{panel.Port}; base-uri 'self'; form-action 'none'; "
            + "frame-ancestors 'none'";
        Assert.Equal(expected, policy);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        PanelFixture panel, HttpMethod method, string path, string host, string? origin, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = $"{host}:{panel.Port}";
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await panel.Client.SendAsync(request, ct);
    }

    private static string PolicyOf(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Content-Security-Policy"));

    private static string NonceOf(string policy) => policy.Split("'nonce-")[1].Split('\'')[0];
}
