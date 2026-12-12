namespace Cade.Adapters.Docker;

internal static class ProxyEnvironment
{
    public const string NoProxy = "localhost,127.0.0.1";

    public static IReadOnlyDictionary<string, string> For(string proxyUrl) =>
        new Dictionary<string, string>
        {
            ["HTTPS_PROXY"] = proxyUrl,
            ["HTTP_PROXY"] = proxyUrl,
            ["https_proxy"] = proxyUrl,
            ["http_proxy"] = proxyUrl,
            ["NO_PROXY"] = NoProxy,
            ["no_proxy"] = NoProxy
        };
}
