using System.Globalization;

namespace Cade.Panel.Security;

internal sealed class LoopbackHostCheck(RequestDelegate next)
{
    private static readonly string[] Names = ["127.0.0.1", "localhost", "[::1]"];

    public static bool Accepts(string host) => Names.Any(name =>
        host.StartsWith(name, StringComparison.OrdinalIgnoreCase) && IsPortOrNothing(host.AsSpan(name.Length)));

    public Task InvokeAsync(HttpContext context)
    {
        if (Accepts(context.Request.Headers.Host.ToString()))
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync("The panel answers to 127.0.0.1, localhost and [::1] only.", context.RequestAborted);
    }

    private static bool IsPortOrNothing(ReadOnlySpan<char> rest) =>
        rest.IsEmpty || (rest[0] == ':' && ushort.TryParse(rest[1..], NumberStyles.None, CultureInfo.InvariantCulture, out _));
}
