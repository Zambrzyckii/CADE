using System.Net;

namespace Cade.Tests.Panel;

[Trait("Category", "Postgres")]
public sealed class PanelHostTests
{
    [Theory]
    [InlineData("127.0.0.1", 200)]
    [InlineData("localhost", 200)]
    [InlineData("evil.example", 403)]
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

    [Fact]
    public async Task Every_answer_carries_the_policy()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var health = await SendAsync(panel, HttpMethod.Get, "/api/health", "127.0.0.1", origin: null, ct);
        using var page = await SendAsync(panel, HttpMethod.Get, "/", "127.0.0.1", origin: null, ct);
        using var refused = await SendAsync(panel, HttpMethod.Get, "/api/health", "evil.example", origin: null, ct);

        var policies = new[] { health, page, refused }.Select(PolicyOf).ToList();
        Assert.All(policies, policy =>
        {
            Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe", policy, StringComparison.Ordinal);
        });
        Assert.NotEqual(NonceOf(policies[0]), NonceOf(policies[1]));
        Assert.DoesNotContain("ws://", policies[2], StringComparison.Ordinal);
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
