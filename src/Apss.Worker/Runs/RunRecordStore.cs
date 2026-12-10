using System.Text.Json;
using System.Text.Json.Serialization;

namespace Apss.Worker.Runs;

public static class RunRecordStore
{
    public const string FileName = "record.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write(string runDirectory, RunRecord record)
    {
        Directory.CreateDirectory(runDirectory);
        var path = Path.Combine(runDirectory, FileName);
        File.WriteAllText(path, JsonSerializer.Serialize(record, Options));
        return path;
    }

    public static RunRecord Read(string path) =>
        JsonSerializer.Deserialize<RunRecord>(File.ReadAllText(path), Options)
            ?? throw new InvalidOperationException($"Run record '{path}' holds a null document.");
}
