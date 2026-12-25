using System.Net;
using Octokit;

namespace Cade.Tests.Adapters.GitHub;

internal sealed class OctokitAnswer(HttpStatusCode status) : IResponse
{
    public object Body => "";

    public IReadOnlyDictionary<string, string> Headers { get; } = new Dictionary<string, string>();

    public ApiInfo ApiInfo => new(
        new Dictionary<string, Uri>(), [], [], "", new RateLimit(0, 0, 0), TimeSpan.Zero);

    public HttpStatusCode StatusCode => status;

    public string ContentType => "application/json";
}
