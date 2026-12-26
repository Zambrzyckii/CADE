namespace Cade.Panel.Security;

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

    private static bool NeedsOwnOrigin(HttpRequest request)
    {
        if (request.Path.StartsWithSegments(HubPath))
        {
            return true;
        }

        var isGetOrHead = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);

        return !isGetOrHead && !HttpMethods.IsOptions(request.Method);
    }
}
