using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;

namespace Cade.Tests.Panel.Api.AgentDocuments;

[Trait("Category", "Postgres")]
public sealed class AgentDocumentEndpointTests : IAsyncLifetime
{
    private const string Run = "one-20261228120000";
    private const string Text = "# Paging\n\nThe list shows 20 rows.\n";
    private const string DocumentRoute = $"/api/runs/{Run}/document";
    private const string PicturesRoute = $"/api/runs/{Run}/pictures";
    private const string PictureRoute = $"{PicturesRoute}/paging.png";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly UriCreationOptions PathAsWritten = new() { DangerousDisablePathAndQueryCanonicalization = true };

    private readonly TempDir _runFolder = new();
    private PanelFixture _panel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _panel = await PanelFixture.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        if (_panel is not null)
        {
            await _panel.DisposeAsync();
        }

        _runFolder.Dispose();
    }

    private string RecordPath => Path.Combine(_runFolder.Path, "record.json");

    private string CopyFolder => Path.Combine(_runFolder.Path, "document");

    private string CopiedPicture => Path.Combine(CopyFolder, "pictures", "paging.png");

    [Fact]
    public async Task A_kept_document_is_served_with_its_pictures()
    {
        WriteDocument(CopyFolder);
        await InsertRunAsync("kept");

        using var document = await GetAsync(DocumentRoute);
        using var picture = await GetAsync(PictureRoute);

        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        var answer = await document.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(Text, answer.GetProperty("text").GetString());
        Assert.Equal(["paging.png"], answer.GetProperty("pictures").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(HttpStatusCode.OK, picture.StatusCode);
        Assert.Equal(Png, await picture.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("image/png", picture.Content.Headers.ContentType?.ToString());
        Assert.Equal("nosniff", Assert.Single(picture.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("same-origin", Assert.Single(picture.Headers.GetValues("Cross-Origin-Resource-Policy")));
    }

    [Fact]
    public async Task A_document_that_was_not_kept_is_not_served()
    {
        WriteDocument(CopyFolder);
        await InsertRunAsync("kept");
        await AssertStatusAsync(HttpStatusCode.OK, DocumentRoute, PictureRoute);

        await SetDocumentAsync(null);
        await AssertStatusAsync(HttpStatusCode.NotFound, DocumentRoute, PictureRoute);

        await SetDocumentAsync("linked");
        await AssertStatusAsync(HttpStatusCode.NotFound, DocumentRoute, PictureRoute);
    }

    [Fact]
    public async Task Only_a_picture_name_is_served()
    {
        WriteDocument(CopyFolder);
        File.WriteAllBytes(Path.Combine(CopyFolder, "pictures", "paging.svg"), Png);
        File.WriteAllBytes(Path.Combine(CopyFolder, "pictures", "PAGING.PNG"), Png);
        File.WriteAllText(RecordPath, "{}");
        await InsertRunAsync("kept");

        await AssertStatusAsync(HttpStatusCode.OK, PictureRoute);
        await AssertStatusAsync(
            HttpStatusCode.NotFound,
            [
                $"{PicturesRoute}/paging.svg",
                $"{PicturesRoute}/PAGING.PNG",
                $"{PicturesRoute}/document.md",
                $"{PicturesRoute}/record.json",
                $"{PicturesRoute}/..%2Frecord.json",
                $"{PicturesRoute}/%2e%2e%2frecord.json",
            ]);
    }

    [Fact]
    public async Task A_file_that_is_no_picture_is_not_served()
    {
        WriteDocument(CopyFolder);
        await InsertRunAsync("kept");

        File.WriteAllText(CopiedPicture, "not a picture");
        await AssertStatusAsync(HttpStatusCode.NotFound, PictureRoute);

        var outside = Path.Combine(_runFolder.Path, "real.png");
        File.WriteAllBytes(outside, Png);
        File.Delete(CopiedPicture);
        File.CreateSymbolicLink(CopiedPicture, outside);
        await AssertStatusAsync(HttpStatusCode.NotFound, PictureRoute);
    }

    [Fact]
    public async Task A_run_that_does_not_exist_is_not_found() => await AssertStatusAsync(
        HttpStatusCode.NotFound,
        "/api/runs/not-a-run/document",
        "/api/runs/not-a-run/pictures/paging.png",
        "/api/runs/two-20261228120000/document",
        "/api/runs/two-20261228120000/pictures/paging.png");

    [Fact]
    public async Task The_handoff_folder_is_never_served()
    {
        WriteDocument(Path.Combine(_runFolder.Path, "handoff"));
        await InsertRunAsync("kept");

        await AssertStatusAsync(HttpStatusCode.NotFound, DocumentRoute, PictureRoute);
    }

    private static void WriteDocument(string folder)
    {
        var pictures = Directory.CreateDirectory(Path.Combine(folder, "pictures")).FullName;
        File.WriteAllText(Path.Combine(folder, "document.md"), Text);
        File.WriteAllBytes(Path.Combine(pictures, "paging.png"), Png);
    }

    private Task<HttpResponseMessage> GetAsync(string path) =>
        _panel.Client.GetAsync(new Uri($"http://127.0.0.1:{_panel.Port}{path}", PathAsWritten), Ct);

    private async Task AssertStatusAsync(HttpStatusCode status, params string[] paths)
    {
        foreach (var path in paths)
        {
            using var response = await GetAsync(path);
            Assert.Equal((path, status), (path, response.StatusCode));
            if (path.Contains("/pictures/", StringComparison.Ordinal))
            {
                Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
            }
        }
    }

    private Task InsertRunAsync(string document) => ExecuteAsync(
        """
        with task as (
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt)
            values ('file', 'one', 'one', 'chore', 'test/sample', 'main', 'one', 'spec', 'gated', 1)
            returning id
        )
        insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
            agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome,
            record_path, document)
        select @id, id, 1, 'implement', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
            now(), 1, 'no_changes', @recordPath, @document
        from task
        """,
        new { id = Run, recordPath = RecordPath, document });

    private Task SetDocumentAsync(string? document) =>
        ExecuteAsync("update runs set document = @document", new { document });

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
