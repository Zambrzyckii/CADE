using System.Security.Cryptography;

namespace Cade.Panel.Security;

internal sealed class ContentSecurityPolicy(RequestDelegate next)
{
    private const int NonceBytes = 16;
    private const string NonceItem = "cade-nonce";

    public static string NonceOf(HttpContext context) => (string)context.Items[NonceItem]!;

    /// <summary>
    /// The Host header enters connect-src only when it names the loopback, so that no foreign text is written into the policy.
    /// </summary>
    public Task InvokeAsync(HttpContext context)
    {
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(NonceBytes));
        context.Items[NonceItem] = nonce;

        var host = context.Request.Headers.Host.ToString();
        var connections = LoopbackHostCheck.Accepts(host) ? $"'self' ws://{host}" : "'self'";

        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy =
            $"default-src 'none'; script-src 'self'; style-src 'self' 'nonce-{nonce}'; img-src 'self'; font-src 'self'; "
            + $"connect-src {connections}; base-uri 'self'; form-action 'none'; frame-ancestors 'none'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers.XFrameOptions = "DENY";
        return next(context);
    }
}
