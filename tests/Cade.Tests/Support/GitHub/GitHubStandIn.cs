using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Support.GitHub;

internal sealed class GitHubStandIn : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<string> _problems;

    private GitHubStandIn(WebApplication app, StandInRepository repository, ConcurrentQueue<string> problems)
    {
        _app = app;
        _problems = problems;
        Repository = repository;
        BaseAddress = new Uri(app.Urls.Single());
    }

    public StandInRepository Repository { get; }

    public Uri BaseAddress { get; }

    // A request that the stand-in does not know or could not answer.
    public IReadOnlyCollection<string> Problems => _problems;

    public static Task<GitHubStandIn> StartAsync(TempRepo remote, CancellationToken ct) => StartAsync(remote, _ => { }, ct);

    // Answers over https, which the settings of the worker demand.
    public static Task<GitHubStandIn> StartAsync(TempRepo remote, TestCertificate certificate, CancellationToken ct) =>
        StartAsync(remote, listen => listen.UseHttps(certificate.Value), ct);

    private static async Task<GitHubStandIn> StartAsync(TempRepo remote, Action<ListenOptions> secure, CancellationToken ct)
    {
        var repository = new StandInRepository(remote);
        var problems = new ConcurrentQueue<string>();
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, secure));
        builder.Services.AddRoutingCore();
        var app = builder.Build();
        app.Use((context, next) => AnswerAsync(context, next, problems));
        new StandInRoutes(repository).MapTo(app);
        app.MapFallback("{*path}", () => Results.StatusCode(StatusCodes.Status501NotImplemented));
        await app.StartAsync(ct);
        return new GitHubStandIn(app, repository, problems);
    }

    // The stop comes first, because a request that is still running would find its services disposed.
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static async Task AnswerAsync(HttpContext context, RequestDelegate next, ConcurrentQueue<string> problems)
    {
        var request = $"{context.Request.Method} {context.Request.Path}{context.Request.QueryString}";
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            problems.Enqueue($"{request} failed with {exception.Message}");
            throw;
        }

        if (context.Response.StatusCode is >= 400 and not StatusCodes.Status404NotFound)
        {
            problems.Enqueue($"{request} was answered with {context.Response.StatusCode}");
        }
    }
}
