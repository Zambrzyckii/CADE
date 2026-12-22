namespace Cade.Domain.Jobs;

public static class JobProgressNames
{
    private static readonly EnumNames<JobProgress> Table = new(new Dictionary<JobProgress, string>
    {
        [JobProgress.None] = "none",
        [JobProgress.Swept] = "swept",
        [JobProgress.Triaged] = "triaged",
    });

    public static string Name(JobProgress progress) => Table.Name(progress);

    public static JobProgress Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out JobProgress progress) => Table.TryParse(name, out progress);
}
