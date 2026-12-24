namespace Cade.Panel.Security;

// A browser also sends the requests of a foreign page, and the rules of CORS do not cover the WebSocket of the hub.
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

    // StartsWithSegments ignores case, as the routing does.
    private static bool NeedsOwnOrigin(HttpRequest request) =>
        request.Path.StartsWithSegments(HubPath)
        || !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method));
}
