using System.Net;

namespace Cade.Tests.Panel.Hosting;

[Trait("Category", "Postgres")]
public sealed class PanelCompositionTests
{
    [Fact]
    public async Task The_panel_starts_without_the_secrets_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var panel = await PanelFixture.StartAsync(ct);

        using var response = await panel.Client.GetAsync("/api/health", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
