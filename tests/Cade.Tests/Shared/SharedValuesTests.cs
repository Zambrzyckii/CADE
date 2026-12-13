using System.Text.Json;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Adapters.Postgres;
using Cade.Application;
using Cade.Application.Secrets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Shared;

public sealed class SharedValuesTests
{
    [Fact]
    public void Appsettings_image_is_the_shared_name_and_claude_version()
    {
        var shared = ReadSharedValues();
        var expected = shared["SANDBOX_IMAGE_NAME"] + ":" + shared["CLAUDE_CODE_VERSION"];
        var actual = ReadCadeSetting("Sandbox", "Image");

        Assert.True(actual == expected, $"appsettings.json has {actual}, deploy/cade.env has {expected}");
    }

    [Fact]
    public void Appsettings_network_and_proxy_are_the_shared_values()
    {
        var shared = ReadSharedValues();
        var network = ReadCadeSetting("Docker", "Network");
        var proxy = ReadCadeSetting("Docker", "ProxyUrl");

        Assert.True(network == shared["SANDBOX_NETWORK"],
            $"appsettings.json has {network}, deploy/cade.env has {shared["SANDBOX_NETWORK"]}");
        Assert.True(proxy == shared["PROXY_URL"],
            $"appsettings.json has {proxy}, deploy/cade.env has {shared["PROXY_URL"]}");
        Assert.True(DockerTestEnvironment.SandboxNetwork == shared["SANDBOX_NETWORK"],
            $"DockerTestEnvironment.cs has {DockerTestEnvironment.SandboxNetwork}, deploy/cade.env has {shared["SANDBOX_NETWORK"]}");
    }

    [Fact]
    public void Test_images_are_the_shared_values()
    {
        var shared = ReadSharedValues();
        var sandbox = shared["SANDBOX_IMAGE_NAME"] + ":" + shared["CLAUDE_CODE_VERSION"];

        Assert.True(TestImages.Sandbox == sandbox, $"TestImages.cs has {TestImages.Sandbox}, deploy/cade.env has {sandbox}");
        Assert.True(TestImages.FakeClaude == shared["FAKE_CLAUDE_IMAGE"],
            $"TestImages.cs has {TestImages.FakeClaude}, deploy/cade.env has {shared["FAKE_CLAUDE_IMAGE"]}");
        Assert.True(TestImages.Alpine == shared["ALPINE_IMAGE"],
            $"TestImages.cs has {TestImages.Alpine}, deploy/cade.env has {shared["ALPINE_IMAGE"]}");
        Assert.True(TestImages.Curl == shared["CURL_IMAGE"],
            $"TestImages.cs has {TestImages.Curl}, deploy/cade.env has {shared["CURL_IMAGE"]}");
    }

    [Fact]
    public void Compose_defines_the_shared_network_and_bridge()
    {
        var shared = ReadSharedValues();
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "deploy", "compose.yaml"));
        var network = "name: " + shared["SANDBOX_NETWORK"];
        var bridge = "com.docker.network.bridge.name: " + shared["SANDBOX_BRIDGE"];

        Assert.True(compose.Contains(network, StringComparison.Ordinal), $"compose.yaml has no line {network}, deploy/cade.env has {shared["SANDBOX_NETWORK"]}");
        Assert.True(compose.Contains(bridge, StringComparison.Ordinal), $"compose.yaml has no line {bridge}, deploy/cade.env has {shared["SANDBOX_BRIDGE"]}");
    }

    [Fact]
    public void Compose_uses_the_shared_postgres_image()
    {
        var shared = ReadSharedValues();
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "deploy", "compose.yaml"));
        var image = "image: " + shared["POSTGRES_IMAGE"];

        Assert.True(compose.Contains(image, StringComparison.Ordinal), $"compose.yaml has no line {image}, deploy/cade.env has {shared["POSTGRES_IMAGE"]}");
    }

    [Fact]
    public void Composed_host_registers_the_shared_secret_keys()
    {
        var shared = ReadSharedValues();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services
            .AddCadeApplication(builder.Configuration)
            .AddCadeQueue(builder.Configuration)
            .AddClaudeCodeAgent()
            .AddDockerSandbox(builder.Configuration)
            .AddFileStorage(builder.Configuration)
            .AddGitWorkspaces()
            .AddMirrorLock()
            .AddGitHarness(builder.Configuration)
            .AddGitHubDelivery(builder.Configuration)
            .AddPostgres(builder.Configuration);
        using var host = builder.Build();

        var registered = host.Services.GetServices<RequiredSecret>().Select(secret => secret.Key.Name).Order().ToList();
        var expected = shared["CADE_SECRET_KEYS"].Split(' ', StringSplitOptions.RemoveEmptyEntries).Order().ToList();

        Assert.True(
            registered.SequenceEqual(expected),
            $"The composed host registers [{string.Join(", ", registered)}], deploy/cade.env has [{string.Join(", ", expected)}]");
    }

    private static Dictionary<string, string> ReadSharedValues()
    {
        var values = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(Path.Combine(RepositoryRoot.Path, "deploy", "cade.env")))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            var value = line[(separator + 1)..];
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            values[line[..separator]] = value;
        }

        return values;
    }

    private static string ReadCadeSetting(string section, string name)
    {
        var path = Path.Combine(RepositoryRoot.Path, "src", "Cade.Worker", "appsettings.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("Cade").GetProperty(section).GetProperty(name).GetString()!;
    }
}
