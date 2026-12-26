using Microsoft.Extensions.FileProviders;

namespace Cade.Panel.Security;

internal sealed class IndexPage(RequestDelegate next, string clientRoot)
{
    public const string ApiPath = "/api";

    private const string FileName = "index.html";
    private const string NoncePlaceholder = "CADE_NONCE";

    /// <summary>
    /// The file holds the placeholder of the nonce, so no other part may answer with it.
    /// The provider resolves the path, because a comparison of the path text would miss one with a doubled slash.
    /// </summary>
    public static bool IsIndexFile(IFileProvider files, PathString path) =>
        files.GetFileInfo(path.Value ?? "").Name == FileName;

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (IsForNextHandler(request))
        {
            await next(context);
            return;
        }

        var response = context.Response;
        if (await ReadPageAsync(context.RequestAborted) is not { } page)
        {
            response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            response.ContentType = "text/plain; charset=utf-8";
            await response.WriteAsync(
                "The panel has no built client. Run dotnet publish src/Cade.Panel.", context.RequestAborted);
            return;
        }

        response.Headers.CacheControl = "no-store";
        response.ContentType = "text/html; charset=utf-8";
        var nonce = ContentSecurityPolicy.NonceOf(context);
        await response.WriteAsync(page.Replace(NoncePlaceholder, nonce, StringComparison.Ordinal), context.RequestAborted);
    }

    private static bool IsForNextHandler(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method))
        {
            return true;
        }

        return request.Path.StartsWithSegments(ApiPath) || request.Path.StartsWithSegments(SameOriginCheck.HubPath);
    }

    private async Task<string?> ReadPageAsync(CancellationToken ct)
    {
        try
        {
            return await File.ReadAllTextAsync(Path.Combine(clientRoot, FileName), ct);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
