using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cade.Tests.Support.GitHub;

/// <summary>
/// A body is read as JSON whatever its content type says, because Octokit sends JSON under the type of a form.
/// Every list is one page.
/// </summary>
internal sealed class StandInRoutes(StandInRepository repository)
{
    private const string ApiPrefix = "/api/v3";

    public void MapTo(IEndpointRouteBuilder app)
    {
        var api = app.MapGroup(ApiPrefix);
        api.MapGet("/user", () => StandInAnswers.User(StandInRepository.Owner));

        var issues = api.MapGroup($"/repos/{StandInRepository.FullName}/issues");
        issues.MapGet("", ListIssues);
        issues.MapPost("", OpenIssueAsync);
        issues.MapGet("/{number:int}", ReadIssue);
        issues.MapPatch("/{number:int}", ChangeIssueAsync);
        issues.MapGet("/{number:int}/comments", ListComments);
        issues.MapPost("/{number:int}/comments", CommentAsync);
        issues.MapPost("/{number:int}/labels", AddLabelsAsync);
        issues.MapDelete("/{number:int}/labels/{label}", RemoveLabel);

        var pullRequests = api.MapGroup($"/repos/{StandInRepository.FullName}/pulls");
        pullRequests.MapGet("", ListPullRequests);
        pullRequests.MapPost("", OpenPullRequestAsync);
        pullRequests.MapGet("/{number:int}", ReadPullRequest);
        pullRequests.MapPatch("/{number:int}", ChangePullRequestAsync);
        pullRequests.MapGet("/{number:int}/reviews", () => Array.Empty<object>());
        pullRequests.MapGet("/{number:int}/comments", () => Array.Empty<object>());
    }

    private static async Task<JsonNode> BodyOf(HttpRequest request) =>
        await JsonNode.ParseAsync(request.Body) ?? throw new InvalidOperationException("The request has no body.");

    private static string Text(JsonNode body, string name) => (string?)body[name] ?? "";

    private static bool Matches(StandInItem item, string? state) => state == "all" || item.IsOpen == (state != "closed");

    private static IResult Created(object answer) => Results.Json(answer, statusCode: StatusCodes.Status201Created);

    private IEnumerable<object> ListIssues(string? state, string? labels, string? creator, string? since, string? direction)
    {
        if (since is not null || direction == "desc")
        {
            throw new InvalidOperationException("The stand-in for GitHub lists issues oldest first and knows no since.");
        }

        var wanted = labels?.Split(',') ?? [];
        var byOwner = creator is null || creator == StandInAnswers.LoginOf(StandInRepository.Owner);
        return repository.Items
            .Where(item => byOwner && Matches(item, state) && wanted.All(item.Labels.Contains))
            .Select(StandInAnswers.Issue);
    }

    private async Task<IResult> OpenIssueAsync(HttpRequest request)
    {
        var body = await BodyOf(request);
        var labels = body["labels"]?.AsArray().Select(label => (string)label!) ?? [];
        var number = repository.OpenIssue(Text(body, "title"), Text(body, "body"), [.. labels]);
        return Created(StandInAnswers.Issue(repository.Item(number)));
    }

    private IResult ReadIssue(int number) =>
        repository.Find(number) is { } item ? Results.Json(StandInAnswers.Issue(item)) : Results.NotFound();

    private async Task<object> ChangeIssueAsync(int number, HttpRequest request)
    {
        if (Text(await BodyOf(request), "state") != "closed")
        {
            throw new InvalidOperationException("The stand-in for GitHub only closes an issue.");
        }

        repository.Close(number);
        return StandInAnswers.Issue(repository.Item(number));
    }

    private IEnumerable<object> ListComments(int number, string? since)
    {
        var from = since is null ? DateTimeOffset.MinValue : DateTimeOffset.Parse(since, CultureInfo.InvariantCulture);
        return repository.Item(number).Comments.Where(comment => comment.CreatedAt >= from).Select(StandInAnswers.Comment);
    }

    private async Task<IResult> CommentAsync(int number, HttpRequest request) =>
        Created(StandInAnswers.Comment(repository.Comment(number, Text(await BodyOf(request), "body"))));

    private async Task<object> AddLabelsAsync(int number, HttpRequest request)
    {
        foreach (var label in (await BodyOf(request)).AsArray())
        {
            repository.AddLabel(number, (string)label!);
        }

        return StandInAnswers.LabelsOf(repository.Item(number));
    }

    private IResult RemoveLabel(int number, string label) =>
        repository.RemoveLabel(number, label)
            ? Results.Json(StandInAnswers.LabelsOf(repository.Item(number)))
            : Results.NotFound();

    private IEnumerable<object> ListPullRequests(string? state, string? head, string? @base)
    {
        var branch = head?[(head.IndexOf(':', StringComparison.Ordinal) + 1)..];
        return repository.Items
            .Where(item => item.IsPullRequest && Matches(item, state))
            .Where(item => branch is null || item.Branches?.Head == branch)
            .Where(item => @base is null || item.Branches?.Base == @base)
            .Select(PullRequestAnswer);
    }

    private async Task<IResult> OpenPullRequestAsync(HttpRequest request)
    {
        var body = await BodyOf(request);
        var branches = new StandInBranches(Head: Text(body, "head"), Base: Text(body, "base"));
        var number = repository.OpenPullRequest(Text(body, "title"), Text(body, "body"), branches);
        return Created(PullRequestAnswer(repository.Item(number)));
    }

    private object ReadPullRequest(int number) => PullRequestAnswer(repository.Item(number));

    private async Task<object> ChangePullRequestAsync(int number, HttpRequest request)
    {
        var body = await BodyOf(request);
        if (body["body"] is null || body["state"] is not null)
        {
            throw new InvalidOperationException("The stand-in for GitHub only changes the text of a pull request.");
        }

        repository.WriteBody(number, Text(body, "body"));
        return PullRequestAnswer(repository.Item(number));
    }

    private object PullRequestAnswer(StandInItem item) => StandInAnswers.PullRequest(item, repository.HeadCommit(item));
}
