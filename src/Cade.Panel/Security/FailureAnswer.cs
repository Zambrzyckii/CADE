using Cade.Domain.Errors;

namespace Cade.Panel.Security;

// An exception that leaves the pipeline is logged by Kestrel as it is, and its bare 500 has none of the headers.
internal sealed class FailureAnswer(RequestDelegate next, FailureText failureText, ILogger<FailureAnswer> logger)
{
    private const string ReadFailed = "The panel could not read the database.";

    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;

        // Only the headers of the policy stand now. A later part may leave some, such as a length, that no longer fit.
        var kept = response.Headers.ToArray();
        try
        {
            await next(context);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException
            && context.RequestAborted.IsCancellationRequested)
        {
            // The browser went away, which is no failure of the panel.
        }
        catch (Exception exception)
        {
            var failure = failureText.Of(exception);
            Log.RequestFailed(logger, failure);
            if (response.HasStarted)
            {
                // The status is gone already, so only a broken connection tells that the answer is not whole.
                context.Abort();
                return;
            }

            response.Clear();
            foreach (var (name, value) in kept)
            {
                response.Headers[name] = value;
            }

            // A stored value that the code cannot read is for the owner to see, with its table and its row.
            await WriteAnswerAsync(context, exception is StoredDataException ? failure : ReadFailed);
        }
    }

    // The API answers in JSON, as its client reads it. Error is what a path below /api answers with.
    private static Task WriteAnswerAsync(HttpContext context, string error)
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        if (context.Request.Path.StartsWithSegments(IndexPage.ApiPath))
        {
            return context.Response.WriteAsJsonAsync(new { error }, context.RequestAborted);
        }

        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync("The panel could not answer the request.", context.RequestAborted);
    }
}
