using Docker.DotNet;

namespace Cade.Tests.Support;

public static class DockerTestEnvironment
{
    public const string SandboxNetwork = "cade-sandbox";

    public const string ProxyContainer = "cade-proxy";

    public static void Require(params string[] images)
    {
        using var docker = new DockerClientBuilder().Build();
        foreach (var image in images)
        {
            RequireImage(docker, image);
        }

        RequireNetwork(docker, SandboxNetwork);
    }

    private static void RequireImage(DockerClient docker, string image)
    {
        try
        {
            docker.Images.InspectImageAsync(image).GetAwaiter().GetResult();
        }
        catch (DockerImageNotFoundException)
        {
            var fix = image.StartsWith("cade/sandbox", StringComparison.Ordinal)
                ? "scripts/build-sandbox-image.sh"
                : "scripts/build-test-images.sh";
            throw new InvalidOperationException($"Docker image {image} is missing. Run {fix}.");
        }
    }

    private static void RequireNetwork(DockerClient docker, string network)
    {
        try
        {
            docker.Networks.InspectNetworkAsync(network).GetAwaiter().GetResult();
        }
        catch (DockerNetworkNotFoundException)
        {
            throw new InvalidOperationException(
                $"Docker network {network} is missing. Run docker compose -f deploy/compose.yaml up -d.");
        }
    }
}
