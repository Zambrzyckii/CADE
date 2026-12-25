using Cade.Domain.Errors;

namespace Cade.Panel.Security;

/// <summary>
/// Without it Kestrel logs an exception that leaves the pipeline as it is, and its bare 500 has none of the policy headers.
/// </summary>
internal sealed class FailureAnswer(RequestDelegate next, FailureText failureText, ILogger<FailureAnswer> logger)
{
    private const string NoCause = "The panel could not answer the request.";

    /// <summary>
    /// The headers are copied before the next part runs, when only those of the policy stand.
    /// They are written back after Clear, because a later part may leave some, such as a length, that no longer fit.
    /// A request that was aborted means that the browser went away, which is no failure and is not logged.
    /// A started answer is aborted, because its status is gone and only a broken connection tells that it is not whole.
    /// Only a <see cref="StoredDataException"/> answers with its message, because its table and its row are for the owner to see.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;

        var kept = response.Headers.ToArray();
        try
        {
            await next(context);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException
            && context.RequestAborted.IsCancellationRequested)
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

    /// <summary>
    /// A path below the API answers in JSON with the error, as its client reads it.
    /// Any other path answers with a fixed text.
    /// </summary>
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
