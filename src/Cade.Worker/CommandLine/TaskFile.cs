using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Worker.CommandLine;

public static class TaskFile
{
    private const string Extension = ".md";

    public static TaskSpec Read(string path)
    {
        var source = $"Task file '{path}'";
        var fileName = Path.GetFileName(path);
        var name = fileName.EndsWith(Extension, StringComparison.Ordinal) ? fileName[..^Extension.Length] : fileName;
        if (!TaskId.TryParse(name, out var id))
        {
            throw new InvalidInputException(
                $"{source} is invalid, the file name '{fileName}' must be lowercase words joined by '-' and end with {Extension}.");
        }

        return TaskSpec.Parse(id, File.ReadAllText(path), source);
    }
}
