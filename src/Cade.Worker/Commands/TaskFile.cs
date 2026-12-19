using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Worker.Commands;

public static class TaskFile
{
    private const string Extension = ".md";

    public static TaskSpec Read(string path)
    {
        var source = $"Task file '{path}'";
        var fileName = Path.GetFileName(path);
        var name = fileName.EndsWith(Extension, StringComparison.Ordinal) ? fileName[..^Extension.Length] : fileName;
        if (!TaskId.TryParse(name, out var id, out _))
        {
            throw new InvalidInputException(
                $"{source} is invalid, the file name '{fileName}' must be lowercase words joined by '-' "
                + $"and end with {Extension}.");
        }

        return TaskSpec.Parse(id, ReadText(path, source), source);
    }

    private static string ReadText(string path, string source)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidInputException($"{source} does not exist.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidInputException($"{source} cannot be read: {exception.Message.TrimEnd('.')}.", exception);
        }
    }
}
