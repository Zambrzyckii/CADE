namespace Cade.Panel.Security;

/// <summary>
/// A browser also sends the requests of a foreign page, and the rules of CORS do not cover the WebSocket of the hub.
/// </summary>
internal sealed class SameOriginCheck(RequestDelegate next)
{
    public const string HubPath = "/hub";

    public Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!NeedsOwnOrigin(request) || request.Headers.Origin.ToString() == "http://" + request.Headers.Host.ToString())
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync("The request needs the origin of the panel.", context.RequestAborted);
    }

    /// <summary>The path of the hub is matched with StartsWithSegments, which ignores case as the routing does.</summary>
    private static bool NeedsOwnOrigin(HttpRequest request) =>
        request.Path.StartsWithSegments(HubPath)
        || !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method));
}
