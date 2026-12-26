using Docker.DotNet;

namespace Cade.Tests.Support.Containers;

public static class DockerTestEnvironment
{
    public const string ProxyContainer = "cade-proxy";

    public static void Require(params string[] images)
    {
        using var docker = new DockerClientBuilder().Build();
        foreach (var image in images)
        {
            RequireImage(docker, image);
        }

        RequireContainer(docker, ProxyContainer);
    }

    private static void RequireImage(DockerClient docker, string image)
    {
        try
        {
            docker.Images.InspectImageAsync(image).GetAwaiter().GetResult();
        }
        catch (DockerImageNotFoundException)
        {
            var fix = image switch
            {
                _ when image.StartsWith("cade/sandbox", StringComparison.Ordinal) => "scripts/build-sandbox-image.sh",
                TestImages.Postgres => "docker compose -f deploy/compose.yaml up -d --wait",
                _ => "scripts/build-test-images.sh"
            };
            throw new InvalidOperationException($"Docker image {image} is missing. Run {fix}.");
        }
    }

    private static void RequireContainer(DockerClient docker, string container)
    {
        try
        {
            var inspected = docker.Containers.InspectContainerAsync(container).GetAwaiter().GetResult();
            if (inspected.State is not { Running: true })
            {
                throw new InvalidOperationException(
                    $"Docker container {container} is not running. Run docker compose -f deploy/compose.yaml up -d --wait.");
            }
        }
        catch (DockerContainerNotFoundException)
        {
            throw new InvalidOperationException(
                $"Docker container {container} is missing. Run docker compose -f deploy/compose.yaml up -d --wait.");
        }
    }
}
