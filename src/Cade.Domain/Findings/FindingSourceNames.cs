namespace Cade.Domain.Findings;

public static class FindingSourceNames
{
    private static readonly EnumNames<FindingSource> Table = new(new Dictionary<FindingSource, string>
    {
        [FindingSource.Reviewer] = "reviewer",
        [FindingSource.Sweep] = "sweep",
    });

    public static string Name(FindingSource source) => Table.Name(source);

    public static FindingSource Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out FindingSource source) => Table.TryParse(name, out source);
}
