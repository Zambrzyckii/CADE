using Cade.Domain.Errors;

namespace Cade.Panel.Security;

internal sealed class FailureAnswer(RequestDelegate next, FailureText failureText, ILogger<FailureAnswer> logger)
{
    private const string NoCause = "The panel could not answer the request.";

    /// <summary>
    /// The headers are copied first and written back after Clear, because a later part may leave some that no longer fit.
    /// A request that was aborted means that the browser went away, which is no failure and is not logged.
    /// A started answer is aborted, because its status is gone and only a broken connection tells that it is not whole.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;

        var kept = response.Headers.ToArray();
        try
        {
            await next(context);
        }
        catch (Exception exception) when (IsAbortedRequest(exception, context))
        {
        }
        catch (Exception exception)
        {
            Log.RequestFailed(logger, failureText.Of(exception));
            if (response.HasStarted)
            {
                context.Abort();
                return;
            }

            response.Clear();
            foreach (var (name, value) in kept)
            {
                response.Headers[name] = value;
            }

            await WriteAnswerAsync(context, exception is StoredDataException ? failureText.MessageOf(exception) : NoCause);
        }
    }

    private static bool IsAbortedRequest(Exception exception, HttpContext context) =>
        exception is OperationCanceledException or IOException && context.RequestAborted.IsCancellationRequested;

    private static Task WriteAnswerAsync(HttpContext context, string error)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        if (context.Request.Path.StartsWithSegments(IndexPage.ApiPath))
        {
            return context.Response.WriteAsJsonAsync(new { error }, context.RequestAborted);
        }

        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync(NoCause, context.RequestAborted);
    }
}
