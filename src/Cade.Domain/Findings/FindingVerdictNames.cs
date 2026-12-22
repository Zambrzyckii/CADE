namespace Cade.Domain.Findings;

public static class FindingVerdictNames
{
    private static readonly EnumNames<FindingVerdict> Table = new(new Dictionary<FindingVerdict, string>
    {
        [FindingVerdict.File] = "file",
        [FindingVerdict.Reject] = "reject",
        [FindingVerdict.Duplicate] = "duplicate",
    });

    public static string Name(FindingVerdict verdict) => Table.Name(verdict);

    public static FindingVerdict Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out FindingVerdict verdict) => Table.TryParse(name, out verdict);
}
