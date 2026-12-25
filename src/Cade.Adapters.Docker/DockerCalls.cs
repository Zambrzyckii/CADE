using Cade.Domain.Errors;
using Docker.DotNet;

namespace Cade.Adapters.Docker;

/// <summary>
/// The one place where a Docker.DotNet failure becomes a CADE exception.
/// A DockerApiException with a status of 500 or more becomes a <see cref="TransientException"/>.
/// Any other one becomes an <see cref="UnavailableException"/>, because the machine needs an operator.
/// A call that handles a Docker exception on purpose, such as for a container that is gone, catches it inside the guarded call.
/// A call that knows what the operator has to do passes that text as message.
/// </summary>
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

    public static Task Guard(Func<Task> call, string? message = null) =>
        Guard(
            async () =>
            {
                await call();
                return true;
            },
            message);
}
