namespace Cade.Domain.Tasks;

public static class TaskSourceNames
{
    private static readonly EnumNames<TaskSource> Table = new(new Dictionary<TaskSource, string>
    {
        [TaskSource.File] = "file",
        [TaskSource.GitHubIssue] = "github_issue",
    });

    public static string Name(TaskSource source) => Table.Name(source);

    public static TaskSource Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out TaskSource source) => Table.TryParse(name, out source);
}
