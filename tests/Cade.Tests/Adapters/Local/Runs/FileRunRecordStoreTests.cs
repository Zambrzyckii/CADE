using System.Text.Json;
using System.Text.Json.Nodes;
using Cade.Adapters.Local.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Runs.Record;

namespace Cade.Tests.Adapters.Local.Runs;

public sealed class FileRunRecordStoreTests : IDisposable
{
    private static readonly string[] FieldNames =
    [
        "runId", "kind", "taskId", "repo", "baseBranch", "baseCommit", "repoCommit", "repoDirty", "harnessTree",
        "harnessDirty", "agentCli", "agentVersion", "model", "imageId", "runtime", "sessionId", "subtype", "isError", "numTurns",
        "totalCostUsd", "toolCalls", "exitCode", "startedAt", "duration", "outcome", "error", "jobId", "document"
    ];

    private readonly TempDir _runs = new();
    private readonly FileRunRecordStore _store;

    public FileRunRecordStoreTests() =>
        _store = new FileRunRecordStore(new RunDirectoryLayout(_runs.Path), TestStorage.Under(_runs.Path));

    public void Dispose() => _runs.Dispose();

    [Fact]
    public async Task Record_is_written_with_the_documented_field_names()
    {
        using var json = await SaveAndRead(SampleRun.Record());

        var root = json.RootElement;
        Assert.Equal(FieldNames, root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("t1-20261210080910", root.GetProperty("runId").GetString());
        Assert.Equal("t1", root.GetProperty("taskId").GetString());
        Assert.Equal("acme/widgets", root.GetProperty("repo").GetString());
        Assert.Equal("main", root.GetProperty("baseBranch").GetString());
        Assert.Equal(SampleRun.BaseCommit, root.GetProperty("baseCommit").GetString());
        Assert.Equal("a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1", root.GetProperty("repoCommit").GetString());
        Assert.True(root.GetProperty("repoDirty").GetBoolean());
        Assert.Equal("e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1e1", root.GetProperty("harnessTree").GetString());
        Assert.False(root.GetProperty("harnessDirty").GetBoolean());
        Assert.Equal("2.1.340", root.GetProperty("agentVersion").GetString());
        Assert.Equal("claude-sonnet-5-5", root.GetProperty("model").GetString());
        Assert.Equal("sha256:abc", root.GetProperty("imageId").GetString());
        Assert.Equal("docker", root.GetProperty("runtime").GetString());
        Assert.Equal("s1", root.GetProperty("sessionId").GetString());
        Assert.Equal("success", root.GetProperty("subtype").GetString());
        Assert.False(root.GetProperty("isError").GetBoolean());
        Assert.Equal(7, root.GetProperty("numTurns").GetInt32());
        Assert.Equal(0.12m, root.GetProperty("totalCostUsd").GetDecimal());
        Assert.Equal(5, root.GetProperty("toolCalls").GetInt32());
        Assert.Equal(0, root.GetProperty("exitCode").GetInt64());
        Assert.Equal(
            new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero), root.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal("00:01:35", root.GetProperty("duration").GetString());
        Assert.Equal("Committed", root.GetProperty("outcome").GetString());
        Assert.False(root.TryGetProperty("pullRequest", out _));
    }

    [Fact]
    public async Task Record_with_claude_version_still_reads()
    {
        var record = SampleRun.Record();
        var json = JsonNode.Parse(await File.ReadAllTextAsync(
            await _store.SaveAsync(record, CancellationToken.None), TestContext.Current.CancellationToken))!.AsObject();
        json["claudeVersion"] = json["agentVersion"]!.DeepClone();
        json.Remove("agentCli");
        json.Remove("agentVersion");

        var document = RunRecordDocument.Parse(json.ToJsonString());

        Assert.Equal("Claude Code", document.AgentCli);
        Assert.Equal("2.1.340", document.AgentVersion);
        Assert.Equal(RunRecordDocument.From(record), document);
    }

    [Fact]
    public async Task The_record_file_carries_the_document()
    {
        var record = SampleRun.Record();
        record = record with { Result = record.Result with { Document = AgentDocumentOutcome.Linked } };

        var path = await _store.SaveAsync(record, CancellationToken.None);

        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        Assert.Contains("\"document\": \"Linked\"", text);
        Assert.Equal(AgentDocumentOutcome.Linked, RunRecordDocument.Parse(text).Document);

        var older = JsonNode.Parse(text)!.AsObject();
        older.Remove("document");

        Assert.Null(RunRecordDocument.Parse(older.ToJsonString()).Document);
    }

    private async Task<JsonDocument> SaveAndRead(RunRecord record) =>
        JsonDocument.Parse(await File.ReadAllTextAsync(await _store.SaveAsync(record, CancellationToken.None)));
}
