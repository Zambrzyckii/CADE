namespace Cade.Domain.Repositories.Items;

public static class CommitChecksStatusNames
{
    private static readonly EnumNames<CommitChecksStatus> Table = new(new Dictionary<CommitChecksStatus, string>
    {
        [CommitChecksStatus.None] = "none",
        [CommitChecksStatus.Running] = "running",
        [CommitChecksStatus.Passed] = "passed",
        [CommitChecksStatus.Failed] = "failed",
    });

    public static string Name(CommitChecksStatus status) => Table.Name(status);

    public static CommitChecksStatus Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out CommitChecksStatus status) => Table.TryParse(name, out status);
}
