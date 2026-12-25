using System.Globalization;

namespace Cade.Panel.Security;

/// <summary>
/// A foreign page can point its own domain at 127.0.0.1, and then only the Host header tells it from the panel.
/// </summary>
internal sealed class LoopbackHostCheck(RequestDelegate next)
{
    private static readonly string[] Names = ["127.0.0.1", "localhost", "[::1]"];

    /// <summary>
    /// Any port passes, because the owner reaches the panel through a tunnel on another local port.
    /// Accepts "localhost", "LOCALHOST:18080" and "[::1]:9000".
    /// Rejects "evil.example", "localhost." and "a@localhost".
    /// </summary>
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

    /// <summary>Accepts "" and ":18080". Rejects ".", ":" and ":1x".</summary>
    private static bool IsPortOrNothing(ReadOnlySpan<char> rest) =>
        rest.IsEmpty || (rest[0] == ':' && ushort.TryParse(rest[1..], NumberStyles.None, CultureInfo.InvariantCulture, out _));
}
