using Cade.Domain.Errors;
using Docker.DotNet;

namespace Cade.Adapters.Docker;

internal static class DockerCalls
{
    public static async Task<T> Guard<T>(Func<Task<T>> call, string? message = null)
    {
        try
        {
            return await call();
        }
        catch (DockerApiException exception)
        {
            var status = (int)exception.StatusCode;
            var text = message ?? $"Docker answered {status}: {exception.ResponseBody?.Trim()}";
            EnvironmentException translated = status >= 500
                ? new TransientException(text, exception)
                : new UnavailableException(text, exception);
            throw translated;
        }
    }

    public static Task Guard(Func<Task> call, string? message = null)
    {
        var returning = async () =>
        {
            await call();
            return true;
        };

        return Guard(returning, message);
    }
}
