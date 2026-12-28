namespace Cade.Tests.Support.RepositoryHost;

public sealed record StubRequest(
    string Method, string Path, string Query, string? Authorization, string Body, string RawTarget);
