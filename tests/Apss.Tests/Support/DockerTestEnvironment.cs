using Docker.DotNet;

namespace Apss.Tests.Support;

public static class DockerTestEnvironment
{
    public const string SandboxNetwork = "apss-sandbox";

    public static void Require(params string[] images)
    {
        using var docker = new DockerClientBuilder().Build();
        foreach (var image in images)
        {
            RequireImage(docker, image);
        }

        RequireNetwork(docker, SandboxNetwork);
    }

    private static void RequireImage(IDockerClient docker, string image)
    {
        try
        {
            docker.Images.InspectImageAsync(image).GetAwaiter().GetResult();
        }
        catch (DockerImageNotFoundException)
        {
            var fix = image.StartsWith("apss/sandbox", StringComparison.Ordinal)
                ? "scripts/build-sandbox-image.sh"
                : "scripts/build-test-images.sh";
            throw new InvalidOperationException($"Docker image {image} is missing. Run {fix}.");
        }
    }

    private static void RequireNetwork(IDockerClient docker, string network)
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
