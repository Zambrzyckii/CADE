using Cade.Domain;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;

namespace Cade.Adapters.Local.Harness;

internal sealed class ProjectRouter(string harnessRoot)
{
    public const string FileName = "projects.json";

    public ProjectName? ProjectOf(RepositoryId repository)
    {
        var path = Path.Combine(harnessRoot, FileName);
        if (!File.Exists(path))
        {
            throw new InvalidInputException($"Harness file '{path}' does not exist.");
        }

        var document = ProjectFiles.Deserialize<RouterDocument>(path, File.ReadAllText(path));
        if (document.Projects.Any(entry => entry is null))
        {
            throw ProjectFiles.Invalid(path, "projects must not hold null");
        }

        var repositories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var projects = new HashSet<string>(StringComparer.Ordinal);
        ProjectName? found = null;
        foreach (var entry in document.Projects)
        {
            var listed = ParseRepository(path, entry.Repository);
            if (!Slug.TryParse(entry.Project, out _))
            {
                throw ProjectFiles.Invalid(path, $"project '{entry.Project}' must be lowercase words joined by '-'");
            }

            if (!repositories.Add(listed.ToString()))
            {
                throw ProjectFiles.Invalid(path, $"repository '{entry.Repository}' is listed twice");
            }

            if (!projects.Add(entry.Project))
            {
                throw ProjectFiles.Invalid(path, $"project '{entry.Project}' is listed twice");
            }

            if (string.Equals(listed.ToString(), repository.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                found = ProjectName.Parse(entry.Project);
            }
        }

        return found;
    }

    private static RepositoryId ParseRepository(string path, string value)
    {
        try
        {
            return RepositoryId.Parse(value);
        }
        catch (InvalidInputException error)
        {
            throw ProjectFiles.Invalid(path, error.Message.TrimEnd('.'));
        }
    }
}

internal sealed class RouterDocument
{
    public required List<RouterEntry> Projects { get; init; }
}

internal sealed class RouterEntry
{
    public required string Repository { get; init; }

    public required string Project { get; init; }
}
