using Cade.Application.Panel;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Panel.Api.Runs;

namespace Cade.Panel.Api.AgentDocuments;

internal static class AgentDocumentEndpoints
{
    private const string ResourcePolicyHeader = "Cross-Origin-Resource-Policy";
    private const string ResourcePolicy = "same-origin";

    public static async Task<IResult> DocumentAsync(
        string id, IPanelQueries queries, IAgentDocumentStore documents, CancellationToken ct)
    {
        if (await FindKeptRowAsync(id, queries, ct) is not { } row)
        {
            return Results.NotFound();
        }

        return documents.FindCopy(row.RecordPath) is { } copy
            ? Results.Ok(new AgentDocumentDto(copy.Text, [.. copy.Pictures.Select(picture => picture.Value)]))
            : Results.NotFound();
    }

    public static async Task<IResult> PictureAsync(
        string id, string name, HttpContext http, IPanelQueries queries, IAgentDocumentStore documents,
        CancellationToken ct)
    {
        if (await FindKeptRowAsync(id, queries, ct) is not { } row)
        {
            return Results.NotFound();
        }

        if (!PictureName.TryParse(name, out var pictureName, out _))
        {
            return Results.NotFound();
        }

        if (documents.FindPicture(row.RecordPath, pictureName) is not { } picture)
        {
            return Results.NotFound();
        }

        http.Response.Headers[ResourcePolicyHeader] = ResourcePolicy;
        return Results.Text(picture.Content.Span, PictureFormats.ContentType(picture.Format));
    }

    private static async Task<RunRow?> FindKeptRowAsync(string id, IPanelQueries queries, CancellationToken ct)
    {
        if (RunsEndpoints.RunIdOf(id) is not { } run)
        {
            return null;
        }

        var row = await queries.FindRunAsync(run, ct);
        return row is { Document: AgentDocumentOutcome.Kept } ? row : null;
    }
}
