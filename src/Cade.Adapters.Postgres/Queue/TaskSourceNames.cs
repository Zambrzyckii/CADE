using Cade.Application.Queue;

namespace Cade.Adapters.Postgres.Queue;

internal static class TaskSourceNames
{
    public static string ToDb(TaskSource source) => source switch
    {
        TaskSource.File => "file",
        TaskSource.GitHubIssue => "github_issue",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    public static TaskSource Parse(string value)
    {
        foreach (var source in Enum.GetValues<TaskSource>())
        {
            if (ToDb(source) == value)
            {
                return source;
            }
        }

        throw new InvalidOperationException($"Unknown task source '{value}' in the database.");
    }
}
